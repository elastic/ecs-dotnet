// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;

namespace Elastic.CommonSchema;

/// <summary>
/// Finds the id of the container the process runs in, the way the Elastic APM agents do (the metadata spec of elastic/apm):
/// the cgroup of the process, <c>/proc/self/cgroup</c>, and with cgroup v2, where that says <c>0::/</c>, the mount that provides
/// <c>/etc/hostname</c> in <c>/proc/self/mountinfo</c>.
/// <para>
/// One difference: an id is always one of the forms a container runtime makes (64 hexadecimal characters, a UUID like form, or 32 hexadecimal
/// characters and a number for AWS ECS). The spec takes the last path element as is when it finds a Kubernetes pod; a name that is no id is no <c>container.id</c> here.
/// </para>
/// </summary>
internal static class ContainerIdDiscovery
{
	internal const string CgroupPath = "/proc/self/cgroup";
	internal const string MountInfoPath = "/proc/self/mountinfo";

	/// <summary> Reads the files of the process, if there are any (Linux), and finds the container id in them. </summary>
	internal static string? Discover() => Discover(ReadLines);

	/// <summary> Finds the container id with <paramref name="read"/> giving the lines of a file, or null when it does not exist. </summary>
	internal static string? Discover(Func<string, IEnumerable<string>?> read)
	{
		var fromCgroup = FromCgroup(read(CgroupPath));
		return fromCgroup ?? FromMountInfo(read(MountInfoPath));
	}

	private static IEnumerable<string>? ReadLines(string path)
	{
		try
		{
			return System.IO.File.Exists(path) ? System.IO.File.ReadAllLines(path) : null;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	/// <summary> The container id of the first line of <c>/proc/self/cgroup</c> (<c>hierarchy-ID:controller-list:cgroup-path</c>) that has one. </summary>
	internal static string? FromCgroup(IEnumerable<string>? lines)
	{
		if (lines == null)
			return null;
		foreach (var line in lines)
		{
			if (line == null)
				continue;
			var parts = line.Split(new[] { ':' }, 3);
			if (parts.Length < 3)
				continue;
			var id = FromCgroupPath(parts[2].Trim());
			if (id != null)
				return id;
		}
		return null;
	}

	private static string? FromCgroupPath(string path)
	{
		// containerd-cri: <dirname>:cri-containerd:<container-id>, otherwise the last element of the path
		var split = path.LastIndexOf(':');
		if (split < 0)
			split = path.LastIndexOf('/');
		var name = split < 0 ? path : path.Substring(split + 1);

		const string scope = ".scope";
		var isScope = name.EndsWith(scope, StringComparison.Ordinal);
		if (isScope)
			name = name.Substring(0, name.Length - scope.Length);

		if (IsContainerId(name))
			return name;
		if (!isScope)
			return null;
		// docker-<id>.scope: the spec takes everything up to the first hyphen away
		var first = name.IndexOf('-');
		if (first >= 0 && IsContainerId(name.Substring(first + 1)))
			return name.Substring(first + 1);
		// crio-<id>.scope, cri-containerd-<id>.scope, libpod-<id>.scope: the prefix has hyphens of its own. Only the long form is looked for
		// behind them, since a name like vte-spawn-<uuid>.scope is no container
		for (var hyphen = first; hyphen >= 0; hyphen = name.IndexOf('-', hyphen + 1))
		{
			var rest = name.Substring(hyphen + 1);
			if (rest.Length == 64 && AllHex(rest, 0, 64))
				return rest;
		}
		return null;
	}

	/// <summary>
	/// The container id of the mount that provides <c>/etc/hostname</c>, in <c>/proc/self/mountinfo</c>
	/// (<c>mount-id parent-id major:minor root mount-point options ...</c>): its root is a path with the id, <c>/var/lib/docker/containers/&lt;id&gt;/hostname</c>.
	/// </summary>
	internal static string? FromMountInfo(IEnumerable<string>? lines)
	{
		if (lines == null)
			return null;
		foreach (var line in lines)
		{
			if (line == null || !line.Contains("/etc/hostname"))
				continue;
			var fields = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
			// the mount point is the fifth field, and it must be the hostname file
			if (fields.Length < 5 || fields[4] != "/etc/hostname")
				continue;
			var id = FindHex64(fields[3]);
			if (id != null)
				return id;
		}
		return null;
	}

	private static string? FindHex64(string text)
	{
		var run = 0;
		for (var i = 0; i < text.Length; i++)
		{
			run = IsHex(text[i]) ? run + 1 : 0;
			if (run != 64)
				continue;
			// exactly 64: a longer run of hexadecimal characters is no id
			var end = i + 1;
			var start = i - 63;
			if ((end < text.Length && IsHex(text[end])) || (start > 0 && IsHex(text[start - 1])))
			{
				run = 0;
				while (i + 1 < text.Length && IsHex(text[i + 1]))
					i++;
				continue;
			}
			return text.Substring(start, 64);
		}
		return null;
	}

	/// <summary>
	/// 64 hexadecimal characters (docker, containerd, CRI-O, podman); <c>8-4-4-4-4+</c> hexadecimal characters; or 32 hexadecimal characters,
	/// a hyphen and one to ten digits (AWS ECS and Fargate).
	/// </summary>
	internal static bool IsContainerId(string value)
	{
		if (value.Length == 64)
			return AllHex(value, 0, 64);
		if (value.Length >= 28
			&& value[8] == '-' && value[13] == '-' && value[18] == '-' && value[23] == '-'
			&& AllHex(value, 0, 8) && AllHex(value, 9, 4) && AllHex(value, 14, 4) && AllHex(value, 19, 4) && AllHex(value, 24, value.Length - 24))
			return true;
		if (value.Length is >= 34 and <= 43 && value[32] == '-')
		{
			for (var i = 33; i < value.Length; i++)
				if (value[i] < '0' || value[i] > '9')
					return false;
			return AllHex(value, 0, 32);
		}
		return false;
	}

	private static bool AllHex(string value, int start, int length)
	{
		if (length <= 0)
			return false;
		for (var i = start; i < start + length; i++)
			if (!IsHex(value[i]))
				return false;
		return true;
	}

	private static bool IsHex(char c) => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
}
