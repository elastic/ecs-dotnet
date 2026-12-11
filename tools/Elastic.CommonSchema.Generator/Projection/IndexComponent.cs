// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

namespace Elastic.CommonSchema.Generator.Projection
{
	public class IndexComponent
	{
		public string Name { get; }
		public string EcsName { get; }
		public string Component { get; }

		public IndexComponent(string name, string component, string schemaVersion)
		{
			Name = name.PascalCase();
			EcsName = $"ecs_{schemaVersion}_{name}";
			Component = component
				.Replace("\"", "\"\"");
		}
	}
}
