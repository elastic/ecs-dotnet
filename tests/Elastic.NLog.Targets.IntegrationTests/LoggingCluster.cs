using Elasticsearch.IntegrationDefaults;

namespace NLog.Targets.Elastic.IntegrationTests;

/// <summary> Declare our cluster that we want to inject into our test classes </summary>
public class LoggingCluster : TestClusterBase
{
	public LoggingCluster() : base(9201) { }

}
