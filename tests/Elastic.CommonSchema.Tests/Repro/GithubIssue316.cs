// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using AwesomeAssertions;
using TUnit.Core;

namespace Elastic.CommonSchema.Tests.Repro
{
	public class GithubIssue316
	{
		[Test]
		public void Reproduce()
		{
			var json =
				@"{""@timestamp"":""2022-11-08T09:36:37.249Z"",""log.level"":""info"",""message"":""['vo_phi_pkg\\\\runtime_recon.py']"""
				+ @",""ecs"":{""version"":""1.6.0""},""log"":{""logger"":""root"""
				+ @",""origin"":{""file"":{""line"":90,""name"":""main.py""},""function"":""prepare_logging""},""original"":""['vo_phi_pkg\\\\runtime_recon.py']""}"
				+ @",""process"":{""name"":""MainProcess"",""pid"":35436,""thread"":{""id"":13180,""name"":""MainThread""}}}";

			var doc = EcsDocument.Deserialize(json);

			doc.Log.Should().NotBeNull();
			doc.Log.Logger.Should().Be("root");
			doc.Log.Level.Should().Be("info");
			doc.Log.OriginFunction.Should().Be("prepare_logging");
			doc.Log.OriginFileName.Should().Be("main.py");
			doc.Log.OriginFileLine.Should().Be(90);
		}
	}
}
