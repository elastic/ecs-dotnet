// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using AwesomeAssertions;
using CsCheck;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests;

/// <summary>The container id, from the files of the process, the way the Elastic APM agents find it (#461).</summary>
public class ContainerIdDiscoveryTests
{
	private static readonly Gen<char> Hex = Gen.Char["0123456789abcdef"];
	private static readonly Gen<char> HexAnyCase = Gen.Char["0123456789abcdefABCDEF"];
	private static readonly Gen<string> Id64 = Gen.String[Hex, 64, 64];
	private static readonly Gen<string> Segment = Gen.String[Gen.Char["abcdefghijklmnopqrstuvwxyz0123456789_.@"], 1, 12];
	private static readonly Gen<string> Directory = Gen.OneOf(Gen.Const("/"), Segment.List[0, 4].Select(s => "/" + string.Join("/", s) + "/"));
	private static readonly Gen<string> Controllers = Gen.OneOf(Gen.Const(""), Gen.Const("name=systemd"), Gen.Const("cpu,cpuacct"), Gen.Const("memory"));
	private static readonly Gen<int> Hierarchy = Gen.Int[0, 12];

	private static string Line(int hierarchy, string controllers, string path) => $"{hierarchy}:{controllers}:{path}";

	// ---- the cases the Elastic APM agents share

	public static IEnumerable<string> SharedCaseNames()
	{
		using var document = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "container_metadata_discovery.json")));
		return document.RootElement.EnumerateObject().Select(p => p.Name).ToList();
	}

	[Test]
	[MethodDataSource(nameof(SharedCaseNames))]
	public void TheSharedCasesOfTheApmAgents(string name)
	{
		using var document = JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "container_metadata_discovery.json")));
		var testCase = document.RootElement.GetProperty(name);
		var files = testCase.GetProperty("files").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(l => l.GetString()!).ToArray());
		var expected = testCase.GetProperty("containerId").GetString();

		var id = ContainerIdDiscovery.Discover(path => files.TryGetValue(path, out var lines) ? lines : null);

		id.Should().Be(expected);
	}

	// ---- cgroup

	[Test]
	public void AnIdInAnyLayoutOfACgroupPathIsFound()
	{
		var layouts = new (string Name, Func<string, string> Path)[]
		{
			("docker", id => "/docker/" + id),
			("kubepods", id => "/kubepods/burstable/pod90d81341-92de-11e7-8cf2-507b9d4141fa/" + id),
			("systemd docker", id => "/system.slice/docker-" + id + ".scope"),
			("systemd crio", id => "/kubepods.slice/kubepods-burstable.slice/crio-" + id + ".scope"),
			("systemd cri-containerd", id => "/kubepods.slice/cri-containerd-" + id + ".scope"),
			("podman", id => "/machine.slice/libpod-" + id + ".scope"),
			("containerd-cri colon", id => "/kubepods/pod1/cri-containerd:cri-containerd:" + id),
			("ecs", id => "/ecs/" + id[..32] + "/" + id[..32] + "-4015103728"),
		};
		Gen.Select(Id64, Gen.Int[0, layouts.Length - 1], Directory, Hierarchy, Controllers)
			.Sample((id, which, directory, hierarchy, controllers) =>
			{
				var (_, path) = layouts[which];
				var expected = layouts[which].Name == "ecs" ? id[..32] + "-4015103728" : id;
				var line = Line(hierarchy, controllers, path(id));

				ContainerIdDiscovery.FromCgroup(new[] { Line(1, "memory", "/user.slice"), line }).Should().Be(expected, line);
			}, iter: 400);
	}

	[Test]
	public void AnIdThatIsNotOneIsNotFound()
	{
		var wrong = Gen.OneOf(
			Gen.String[Hex, 1, 63],       // too short
			Gen.String[Hex, 65, 80],      // too long
			Id64.Select(Gen.Char["ghijklmnopqrstuvwxyz"], Gen.Int[0, 63], (id, bad, at) => id.Remove(at, 1).Insert(at, bad.ToString())));
		Gen.Select(wrong, Gen.OneOf(Gen.Const("/docker/"), Gen.Const("/system.slice/docker-"), Gen.Const("/kubepods/burstable/pod1/")), Hierarchy)
			.Sample((name, prefix, hierarchy) =>
			{
				var path = prefix.EndsWith("-", StringComparison.Ordinal) ? prefix + name + ".scope" : prefix + name;

				ContainerIdDiscovery.FromCgroup(new[] { Line(hierarchy, "", path) }).Should().BeNull(path);
			}, iter: 400);
	}

	[Test]
	public void WhateverTheFileHoldsThereIsNoExceptionAndAnIdFoundIsOneOfTheForms()
	{
		var line = Gen.String[Gen.OneOf(Gen.Char.AlphaNumeric, Gen.Char[":/-_.= \t"]), 0, 120];
		Gen.Select(line.List[0, 6], line.List[0, 6]).Sample((cgroup, mountinfo) =>
		{
			var fromCgroup = ContainerIdDiscovery.FromCgroup(cgroup);
			var fromMounts = ContainerIdDiscovery.FromMountInfo(mountinfo);

			if (fromCgroup != null)
			{
				ContainerIdDiscovery.IsContainerId(fromCgroup).Should().BeTrue();
				cgroup.Any(l => l.Contains(fromCgroup)).Should().BeTrue("the id is part of a line, and not made up");
			}
			if (fromMounts != null)
			{
				fromMounts.Should().MatchRegex("^[0-9a-fA-F]{64}$");
				mountinfo.Any(l => l.Contains(fromMounts)).Should().BeTrue();
			}
		}, iter: 2000);
	}

	[Test]
	public void TheFirstLineWithAnIdWins()
	{
		Gen.Select(Id64, Id64).Sample((first, second) =>
		{
			var lines = new[] { Line(3, "cpu", "/"), Line(2, "memory", "/docker/" + first), Line(1, "name=systemd", "/docker/" + second) };

			ContainerIdDiscovery.FromCgroup(lines).Should().Be(first);
		}, iter: 200);
	}

	[Test]
	public void AHostWithoutAContainerHasNoId()
	{
		ContainerIdDiscovery.FromCgroup(new[]
		{
			"12:pids:/user.slice/user-1000.slice/session-3.scope",
			"0::/system.slice/ssh.service",
			"1:name=systemd:/user.slice/user-1000.slice/user@1000.service/apps.slice/apps-org.gnome.Terminal.slice/vte-spawn-75bc72bd-6642-4cf5-b62c-0674e11bfc84.scope"
		}).Should().BeNull();
		ContainerIdDiscovery.FromCgroup(new[] { "", "no colons", ":", "::" }).Should().BeNull();
		ContainerIdDiscovery.FromCgroup(null).Should().BeNull();
	}

	// ---- mountinfo

	private static string Mount(int id, string root, string mountPoint) =>
		$"{id} 3984 253:1 {root} {mountPoint} rw,relatime shared:1877 - ext4 /dev/vda1 rw";

	[Test]
	public void TheIdOfTheHostnameMountIsFound()
	{
		var roots = new Func<string, string>[]
		{
			id => $"/var/lib/docker/containers/{id}/hostname",
			id => $"/containers/storage/overlay-containers/{id}/userdata/hostname",
			id => $"/var/lib/containerd/io.containerd.grpc.v1.cri/sandboxes/{id}/hostname",
		};
		Gen.Select(Id64, Gen.Int[0, roots.Length - 1], Gen.Int[1, 9999], Id64.List[0, 3]).Sample((id, which, mountId, otherIds) =>
		{
			var noise = otherIds.Select((other, i) => Mount(i + 1, $"/var/lib/docker/containers/{other}/resolv.conf", "/etc/resolv.conf")).ToList();
			var lines = noise.Append(Mount(mountId, roots[which](id), "/etc/hostname")).Concat(noise).ToList();

			ContainerIdDiscovery.FromMountInfo(lines).Should().Be(id);
		}, iter: 300);
	}

	[Test]
	public void OnlyTheHostnameMountCounts()
	{
		Id64.Sample(id =>
		{
			// the id is in the root of another file, in a mount point that merely mentions the hostname file, or the hostname mount has no id
			ContainerIdDiscovery.FromMountInfo(new[] { Mount(1, $"/var/lib/docker/containers/{id}/resolv.conf", "/etc/resolv.conf") }).Should().BeNull();
			ContainerIdDiscovery.FromMountInfo(new[] { Mount(1, $"/var/lib/docker/containers/{id}/hostname", "/mnt/etc/hostname") }).Should().BeNull();
			ContainerIdDiscovery.FromMountInfo(new[] { Mount(1, "/var/lib/docker/containers/x/hostname", "/etc/hostname") }).Should().BeNull();
			ContainerIdDiscovery.FromMountInfo(new[] { Mount(1, $"/{id}0/hostname", "/etc/hostname") }).Should().BeNull("65 hexadecimal characters are no id");
		}, iter: 100);
	}

	[Test]
	public void ThePrefixOfAScopeIsTakenOffUpToTheFirstHyphen()
	{
		ContainerIdDiscovery.FromCgroup(new[] { "1::/system.slice/runtime-75bc72bd-6642-4cf5-b62c-0674e11bfc84.scope" }).Should().Be("75bc72bd-6642-4cf5-b62c-0674e11bfc84");
		ContainerIdDiscovery.FromCgroup(new[] { "1::/system.slice/vte-spawn-75bc72bd-6642-4cf5-b62c-0674e11bfc84.scope" }).Should().BeNull("only the first hyphen ends the prefix, as the spec has it");
		ContainerIdDiscovery.FromCgroup(new[] { "1::/system.slice/app-75bc72bd-6642-4cf5-b62c-0674e11bfc84" }).Should().BeNull("only a scope has a prefix");
		ContainerIdDiscovery.FromCgroup(new[] { "1::/system.slice/app-03752a671e744971a862edcee6195646-4015103728.scope" }).Should().Be("03752a671e744971a862edcee6195646-4015103728");
	}

	[Test]
	public void ATruncatedMountLineIsSkipped()
	{
		ContainerIdDiscovery.FromMountInfo(new[] { "/etc/hostname", "1 2 3:4 /etc/hostname", "", "   " }).Should().BeNull();
	}

	// ---- both

	[Test]
	public void TheCgroupIsAskedFirstAndTheMountsWhenItHasNoId()
	{
		Gen.Select(Id64, Id64).Sample((fromCgroup, fromMount) =>
		{
			var mounts = new[] { Mount(1, $"/var/lib/docker/containers/{fromMount}/hostname", "/etc/hostname") };
			string[]? Read(string path, string[] cgroup) => path == ContainerIdDiscovery.CgroupPath ? cgroup : mounts;

			ContainerIdDiscovery.Discover(p => Read(p, new[] { "0::/docker/" + fromCgroup })).Should().Be(fromCgroup);
			ContainerIdDiscovery.Discover(p => Read(p, new[] { "0::/" })).Should().Be(fromMount);
			ContainerIdDiscovery.Discover(p => p == ContainerIdDiscovery.CgroupPath ? null : mounts).Should().Be(fromMount);
			ContainerIdDiscovery.Discover(_ => null).Should().BeNull();
		}, iter: 100);
	}

	[Test]
	public void UppercaseIsKeptAsFound()
	{
		Gen.String[HexAnyCase, 64, 64].Sample(id => ContainerIdDiscovery.FromCgroup(new[] { "1::/docker/" + id }).Should().Be(id), iter: 100);
	}

	[Test]
	public void AnIdWithUuidFormIsFound()
	{
		Gen.Select(Gen.String[Hex, 8, 8], Gen.String[Hex, 4, 4], Gen.String[Hex, 4, 4], Gen.String[Hex, 4, 4], Gen.String[Hex, 4, 12])
			.Sample((a, b, c, d, e) =>
			{
				var id = $"{a}-{b}-{c}-{d}-{e}";

				ContainerIdDiscovery.FromCgroup(new[] { "1::/kubepods/pod1/" + id }).Should().Be(id);
			}, iter: 100);
	}
}
