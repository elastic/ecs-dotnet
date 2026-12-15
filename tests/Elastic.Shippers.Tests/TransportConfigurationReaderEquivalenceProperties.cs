// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using CsCheck;
using Elastic.Extensions.Logging.Options;
using Elastic.Transport;
using Elastic.Transport.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

/// <summary>
/// <see cref="ElasticTransportSettingsReader"/> reads the section of <c>Elastic.Transport.Extensions.DependencyInjection</c>: for every
/// section over the keys of that package, both accept it or both reject it, and what they build is the same. The DI package is a test
/// dependency only.
/// </summary>
public class TransportConfigurationReaderEquivalenceProperties
{
	private const string CloudId = "name:ZXUtY2VudHJhbC0xLmF3cy5jbG91ZC5lcy5pbzo0NDMkYWJjJGRlZg==";

	private static int Iterations => int.TryParse(System.Environment.GetEnvironmentVariable("CSCHECK_ITERATIONS"), out var n) ? n : 300;

	private static readonly string[] Times = ["00:00:05", "00:01:00", "00:00:30"];
	private static readonly string[] Flags = ["true", "false"];

	/// <summary> The keys that are set one by one, with the values they take: the last value of a few is one that does not parse </summary>
	private static readonly (string Key, string[] Values)[] Others =
	[
		("Sniffing", Flags), ("RequestTimeout", Times), ("PingTimeout", Times), ("DeadTimeout", Times), ("MaxDeadTimeout", Times), ("MaxRetryTimeout", Times),
		("DnsRefreshTimeout", Times), ("SniffLifeSpan", Times), ("MaximumRetries", ["0", "3"]), ("ConnectionLimit", ["5", "20"]),
		("EnableHttpCompression", Flags), ("DisableAuditTrail", Flags), ("DisablePing", Flags), ("DisableMetaHeader", Flags), ("ThrowExceptions", Flags),
		("SniffOnStartup", Flags), ("SniffOnConnectionFault", Flags), ("CertificateFingerprint", ["AB:CD"]), ("Proxy", ["http://proxy:3128"]),
		("DisableLogging", Flags), ("RequestTimout", ["1"])
	];

	private const string Invalid = "not valid";

	private static readonly string[][] NodeLists = [["http://n1:9200"], ["http://n1:9200", "http://n2:9200"], ["http://n1:9200", "http://n2:9200", "http://n3:9200"], ["not a uri"]];

	/// <summary> A section built from random choices: the first choices pick the pool and the credentials, the rest pick the other keys </summary>
	private static Dictionary<string, string?> Section(int[] choices)
	{
		var section = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
		var target = choices[0] % 8;
		if (target is 0 or 4 or 5)
			section["Uri"] = choices[1] % 7 == 0 ? "not a uri" : "http://uri:9200";
		if (target is 1 or 4 or 6)
			for (var i = 0; i < NodeLists[choices[2] % NodeLists.Length].Length; i++)
				section[$"Nodes:{i}"] = NodeLists[choices[2] % NodeLists.Length][i];
		if (target is 2 or 5 or 6)
			section["CloudId"] = CloudId;

		switch (choices[3] % 6)
		{
			case 1: section["ApiKey"] = "key"; break;
			case 2: section["Username"] = "u"; section["Password"] = "p"; break;
			case 3: section["ApiKey"] = "key"; section["Username"] = "u"; section["Password"] = "p"; break;
			case 4: section["Username"] = "u"; break;
			case 5: section["Password"] = "p"; break;
		}

		for (var i = 0; i < Others.Length; i++)
		{
			var choice = choices[4 + i];
			// most keys are absent, and the key that is misspelled almost always
			if (choice % 100 < (Others[i].Key == "RequestTimout" ? 99 : 80))
				continue;
			// a value that does not parse is rare, so that most sections reach the comparison of what is built
			// the DI package reads DisableLogging when it registers the adapter, not with the rest, where it fails on a value that does not parse as we do
			section[Others[i].Key] = choice / 100 % 25 == 0 && Others[i].Key != "DisableLogging" ? Invalid : Others[i].Values[choice / 100 % Others[i].Values.Length];
		}
		return section;
	}

	private static IConfiguration Configuration(Dictionary<string, string?> section) => new ConfigurationBuilder().AddInMemoryCollection(section).Build();

	private static TransportSnapshot? Describe(Func<TransportConfigurationDescriptor> build)
	{
		try
		{
			using var descriptor = build();
			return TransportSnapshot.Of(descriptor, detailed: true);
		}
		catch (Exception e) when (e is InvalidOperationException or ArgumentException)
		{
			return null;
		}
	}

	[Test, Timeout(120_000)]
	public void BothReadersAcceptTheSameSectionsAndBuildTheSameConfiguration(CancellationToken cancellationToken) =>
		Gen.Int[0, 99_999].Array[4 + Others.Length].Sample(choices =>
		{
			var section = Section(choices);
			var theirs = Describe(() => Configuration(section).ToTransportConfiguration());
			var ours = Describe(() => ElasticTransportSettingsReader.Read(Configuration(section)).CreateConfiguration());

			var same = theirs is null || ours is null ? theirs is null && ours is null : TransportSnapshot.SameOnTheWire(theirs, ours);
			if (!same)
				throw new InvalidOperationException(
					$"section {string.Join(", ", section.Select(kv => $"{kv.Key}={kv.Value}"))}{System.Environment.NewLine}DI package: {theirs}{System.Environment.NewLine}ours:       {ours}");
			return true;
		}, iter: Iterations);

	/// <summary> Configuration providers such as environment variables give an empty string for a key that is set to nothing: both readers must treat it the same </summary>
	[Test]
	public void AnEmptyValueOfAnotherKeyIsReadAsTheDiPackageReadsIt()
	{
		string[] keys = [.. Others.Select(o => o.Key).Where(k => k != "RequestTimout")];
		var bases = new[]
		{
			new Dictionary<string, string?> { ["Uri"] = "http://node:9200" },
			new Dictionary<string, string?> { ["Nodes:0"] = "http://node:9200", ["ApiKey"] = "key" },
			new Dictionary<string, string?> { ["CloudId"] = CloudId, ["Username"] = "u", ["Password"] = "p" }
		};
		var differences = new List<string>();
		foreach (var baseline in bases)
			foreach (var key in keys)
			{
				var section = new Dictionary<string, string?>(baseline, StringComparer.OrdinalIgnoreCase) { [key] = "" };
				var theirs = Describe(() => Configuration(section).ToTransportConfiguration());
				var ours = Describe(() => ElasticTransportSettingsReader.Read(Configuration(section)).CreateConfiguration());
				var same = theirs is null || ours is null ? theirs is null && ours is null : TransportSnapshot.SameOnTheWire(theirs, ours);
				if (!same)
					differences.Add($"{string.Join(", ", section.Select(kv => $"{kv.Key}='{kv.Value}'"))}: DI package {theirs?.ToString() ?? "rejects"}; ours {ours?.ToString() ?? "rejects"}");
			}

		string.Join("\n", differences).Should().BeEmpty();
	}

	/// <summary>
	/// The deliberate difference: the DI package sends an empty <c>ApiKey</c> and rejects an empty <c>CloudId</c> with only a part of the credentials,
	/// here an empty <c>ApiKey</c>, <c>Username</c>, <c>Password</c>, <c>CloudId</c> or <c>Uri</c> is the same as the key being absent.
	/// </summary>
	[Test]
	public void AnEmptyCredentialOrLocationIsTheSameAsAbsent()
	{
		var bases = new[]
		{
			new Dictionary<string, string?> { ["Uri"] = "http://node:9200", ["ApiKey"] = "key", ["CloudId"] = CloudId },
			new Dictionary<string, string?> { ["Nodes:0"] = "http://node:9200", ["Username"] = "u", ["Password"] = "p" },
			new Dictionary<string, string?> { ["CloudId"] = CloudId, ["ApiKey"] = "key", ["Uri"] = "http://node:9200", ["Username"] = "u", ["Password"] = "p" }
		};
		var differences = new List<string>();
		foreach (var baseline in bases)
			foreach (var key in new[] { "Uri", "CloudId", "ApiKey", "Username", "Password" })
			{
				var empty = new Dictionary<string, string?>(baseline, StringComparer.OrdinalIgnoreCase) { [key] = "" };
				var absent = new Dictionary<string, string?>(baseline, StringComparer.OrdinalIgnoreCase);
				absent.Remove(key);
				var withEmpty = Describe(() => ElasticTransportSettingsReader.Read(Configuration(empty)).CreateConfiguration());
				var without = Describe(() => ElasticTransportSettingsReader.Read(Configuration(absent)).CreateConfiguration());
				var same = withEmpty is null || without is null ? withEmpty is null && without is null : TransportSnapshot.SameOnTheWire(withEmpty, without);
				if (!same)
					differences.Add($"{key}='' with {string.Join(", ", absent.Select(kv => kv.Key))}: {withEmpty?.ToString() ?? "rejects"} but absent: {without?.ToString() ?? "rejects"}");
			}

		string.Join("\n", differences).Should().BeEmpty();
	}

	[Test]
	public void TheGeneratorReachesAcceptedAndRejectedSections()
	{
		var accepted = 0;
		var rejected = 0;
		Gen.Int[0, 99_999].Array[4 + Others.Length].Sample(choices =>
		{
			if (Describe(() => Configuration(Section(choices)).ToTransportConfiguration()) is null)
				rejected++;
			else
				accepted++;
		}, iter: Iterations);

		accepted.Should().BeGreaterThan(Iterations / 20, "the property compares configurations for a good share of the sections");
		rejected.Should().BeGreaterThan(Iterations / 20, "and compares the rejections for a good share");
	}

	[Test]
	public void AMisspelledKeyIsRejectedByBoth()
	{
		var section = Configuration(new Dictionary<string, string?> { ["Uri"] = "http://node:9200", ["RequestTimout"] = "00:00:05" });

		FluentActions.Invoking(() => ElasticTransportSettingsReader.Read(section)).Should().Throw<InvalidOperationException>().WithMessage("*RequestTimout*");
		FluentActions.Invoking(() => section.ToTransportConfiguration()).Should().Throw<InvalidOperationException>().WithMessage("*RequestTimout*");
	}

	[Test]
	public void TheKeysOfTheShippersAreAcceptedToo()
	{
		var settings = ElasticTransportSettingsReader.Read(Configuration(new Dictionary<string, string?>
		{
			["NodeUris:0"] = "http://node1:9200", ["NodeUris:1"] = "http://node2:9200", ["NodePoolType"] = "Static", ["ProxyUsername"] = "pu", ["ProxyPassword"] = "pp",
			["Proxy"] = "http://proxy:3128", ["EnableDebugMode"] = "true"
		}));

		settings.NodePoolType.Should().Be(Elastic.Ingest.Elasticsearch.CommonSchema.ElasticNodePoolKind.Static);
		settings.CreateNodePool().Should().BeOfType<StaticNodePool>();
		settings.ProxyUsername.Should().Be("pu");
		settings.EnableDebugMode.Should().BeTrue();
	}
}
