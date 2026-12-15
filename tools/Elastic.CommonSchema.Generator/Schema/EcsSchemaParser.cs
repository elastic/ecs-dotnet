// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Elastic.CommonSchema.Generator.Schema.DTO;
using System.Text.Json;
using System.Text.Json.Nodes;
using YamlDotNet.Serialization;

namespace Elastic.CommonSchema.Generator.Schema
{
	public class EcsSchemaParser
	{
		private readonly string _gitRef;

		public EcsSchemaParser(string gitRef)
		{
			_gitRef = gitRef;
			SpecificationFolder = Path.Combine(CodeConfiguration.SpecificationFolder, gitRef);
			EcsYamlFile = Path.Combine(SpecificationFolder, "Core", "ecs_nested.yml");
			if (!File.Exists(EcsYamlFile)) throw new Exception($"Failed to locate {EcsYamlFile}");
		}

		public string EcsYamlFile { get; }

		public string SpecificationFolder { get; }

		public EcsSchema Parse()
		{

			var contents = File.ReadAllText(EcsYamlFile);

			var deserializer = new Deserializer();
			var yamlObject = deserializer.Deserialize(new StringReader(contents));
			var asJson = SchemaJson.YamlToJson(yamlObject);
			var spec = JsonSerializer.Deserialize<Dictionary<string, FieldSet>>(asJson, SchemaJson.ReadOptions);

			var warnings = SerializeParsedAndCompareWithOriginal(spec, asJson);
			var totalFields = spec.Values.Sum(fs => fs.Fields?.Count ?? 0);
			var templates = ReadTemplates(totalFields);
			var components = ReadComponents();
			var ecsVersion = new Regex("^.*\"ecs_version\":\\s?\"(.*?)\".*$", RegexOptions.Singleline)
				.Replace(templates["composable"], "$1");
			return new EcsSchema(spec.Values.ToList(), warnings, templates, components, _gitRef, ecsVersion);
		}

		private Dictionary<string, string> ReadTemplates(int totalFields)
		{
			// Add headroom for multi-fields, internal fields, and dynamic mappings
			var fieldLimit = totalFields + (int)Math.Ceiling(totalFields * 0.5);

			var templates = new Dictionary<string, string>();
			var templateFiles =
				from directoryPath in Directory.GetDirectories(SpecificationFolder, "*", SearchOption.AllDirectories)
				let dir = new DirectoryInfo(directoryPath)
				from jsonFile in dir.EnumerateFileSystemInfos("*.json")
				select (dir, jsonFile);

			foreach (var (dir, jsonFile) in templateFiles)
			{
				if (dir.Name == "component") continue;

				var json = File.ReadAllText(jsonFile.FullName);
				json = Regex.Replace(json,
					@"(""total_fields""\s*:\s*\{\s*""limit""\s*:\s*)\d+",
					$"${{1}}{fieldLimit}");
				templates.Add(dir.Name, json);
			}
			return templates;
		}
		private Dictionary<string, string> ReadComponents()
		{

			var templates = new Dictionary<string, string>();
			var templateFiles =
				from directoryPath in Directory.GetDirectories(SpecificationFolder, "*", SearchOption.AllDirectories)
				let dir = new DirectoryInfo(directoryPath)
				from jsonFile in dir.EnumerateFileSystemInfos("*.json")
				select (dir, jsonFile);

			foreach (var (dir, jsonFile) in templateFiles)
			{
				if (dir.Name != "component") continue;

				templates.Add(jsonFile.Name.Replace(".json", ""), File.ReadAllText(jsonFile.FullName));
			}
			return templates;
		}


		private List<string> SerializeParsedAndCompareWithOriginal(Dictionary<string, FieldSet> spec, string asJson)
		{
			var serialised = JsonSerializer.SerializeToNode(spec, SchemaJson.WriteOptions);
			var diffs = SchemaJson.Diff(JsonNode.Parse(asJson), serialised);
			return diffs.Select(diff => $"{EcsYamlFile}:{diff}").ToList();
		}
	}
}
