// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using AwesomeAssertions;
using Elastic.Channels;
using Elastic.Channels.DiskSpooling;
using Elastic.Ingest.Elasticsearch.CommonSchema;
using TUnit.Core;

namespace Elastic.Shippers.Tests;

public class SpoolSettingsTests
{
	[Test]
	[Arguments(null)]
	[Arguments("")]
	[Arguments("   ")]
	public void WithoutADirectoryThereIsNoSpool(string? directory)
	{
		var settings = new SpoolSettings { Directory = directory, MaxBytes = 1 };
		settings.Enabled.Should().BeFalse();
		settings.ToOptions().Should().BeNull();
		var buffer = new BufferOptions();
		settings.Apply(buffer);
		buffer.Spool.Should().BeNull();
	}

	[Test]
	public void ADirectoryAloneLeavesTheDefaultsOfTheSpool()
	{
		var options = new SpoolSettings { Directory = " /var/spool/app " }.ToOptions()!;
		var defaults = new DiskSpoolOptions();
		options.Directory.Should().Be("/var/spool/app");
		options.MaxBytes.Should().Be(defaults.MaxBytes);
		options.Durability.Should().Be(defaults.Durability);
		options.FullMode.Should().Be(defaults.FullMode);
		options.MaxAge.Should().Be(defaults.MaxAge);
	}

	[Test]
	public void EachSettingReachesTheOptions()
	{
		var options = new SpoolSettings
		{
			Directory = "/d",
			MaxBytes = 300L * 1024 * 1024,
			Durability = SpoolDurability.FsyncPerBatch,
			FullMode = SpoolFullMode.DropOldest,
			MaxAge = TimeSpan.FromHours(6)
		}.ToOptions()!;
		options.MaxBytes.Should().Be(300L * 1024 * 1024);
		options.Durability.Should().Be(SpoolDurability.FsyncPerBatch);
		options.FullMode.Should().Be(SpoolFullMode.DropOldest);
		options.MaxAge.Should().Be(TimeSpan.FromHours(6));
	}

	[Test]
	public void ASpoolThatIsThereAlreadyIsKept()
	{
		var own = TempDirectory();
		var other = TempDirectory();
		using var spool = new DiskSpool(new DiskSpoolOptions { Directory = own });
		var buffer = new BufferOptions { Spool = spool };
		try
		{
			new SpoolSettings { Directory = other }.Apply(buffer);
			buffer.Spool.Should().BeSameAs(spool);
			Directory.Exists(other).Should().BeFalse("no second spool was made");
		}
		finally { Delete(own); Delete(other); }
	}

	[Test]
	public void ADirectoryGivesTheBufferADiskSpoolOnThatDirectory()
	{
		var directory = TempDirectory();
		var buffer = new BufferOptions();
		try
		{
			new SpoolSettings { Directory = directory }.Apply(buffer);
			buffer.Spool.Should().BeOfType<DiskSpool>();
		}
		finally
		{
			(buffer.Spool as IDisposable)?.Dispose();
			Delete(directory);
		}
	}

	private static string TempDirectory() => Path.Combine(Path.GetTempPath(), "spool-settings-" + Guid.NewGuid().ToString("N"));

	private static void Delete(string directory)
	{
		if (Directory.Exists(directory))
			Directory.Delete(directory, true);
	}
}
