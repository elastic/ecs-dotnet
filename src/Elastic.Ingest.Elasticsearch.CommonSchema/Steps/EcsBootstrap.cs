// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Elastic.CommonSchema;
using Elastic.CommonSchema.Elasticsearch;
using Elastic.Ingest.Elasticsearch.Indices;
using Elastic.Ingest.Elasticsearch.Steps;
using Elastic.Transport;

namespace Elastic.Ingest.Elasticsearch.CommonSchema.Steps
{
	internal static class EcsBootstrapKeys
	{
		/// <summary> Set by <see cref="EcsComponentTemplatesStep"/> when the index template, versioned or not, is on the cluster already </summary>
		public static readonly ContextKey<bool> TemplateExists = new("ecs template exists");
	}

	internal static class EcsBootstrap
	{
		/// <summary> The name of a template of ECS documents: the name of the stream or index with the ECS version </summary>
		public static string Versioned(string name) => $"{name}-{EcsDocument.Version}";

		public static StepPlan Plan(string unversionedName, Func<string?> ilmPolicy, bool dataStream, string? rolloverAlias = null) =>
			StepPlan.Create(
				BootstrapKeys.Available,
				new IIngestStep[]
				{
					new EcsComponentTemplatesStep(unversionedName, ilmPolicy, rolloverAlias),
					dataStream ? new EcsDataStreamTemplateStep(ilmPolicy) : new EcsIndexTemplateStep(ilmPolicy)
				}
			);

		public static async Task<bool> IndexTemplateExistsAsync(ITransport transport, string name, CancellationToken ctx)
		{
			var response = await transport
				.RequestAsync<StringResponse>(HttpMethod.HEAD, $"_index_template/{name}", cancellationToken: ctx)
				.ConfigureAwait(false);
			return response.ApiCallDetails.HttpStatusCode is 200;
		}

		public static async Task<bool> EitherExistsAsync(ITransport transport, string versioned, string unversioned, CancellationToken ctx) =>
			// an older release registered the template without the ECS version in its name: either one is the template,
			// and registering the other would put two templates over the same index pattern
			await IndexTemplateExistsAsync(transport, versioned, ctx).ConfigureAwait(false)
			|| await IndexTemplateExistsAsync(transport, unversioned, ctx).ConfigureAwait(false);

		public static string[] ComposedOf(IEnumerable<string> inferred, string? ilmPolicy, string settingsName)
		{
			var components = new List<string>(inferred);
			if (!string.IsNullOrEmpty(ilmPolicy))
				components.Add(settingsName);
			return components.ToArray();
		}

		public static string IlmSettingsName(string templateName) => $"{templateName}-settings";

		public static string IlmSettingsBody(string? ilmPolicy, bool serverless, string? rolloverAlias = null) =>
			// serverless manages the lifecycle itself and refuses the setting
			serverless || string.IsNullOrEmpty(ilmPolicy)
				? "{ \"template\": { \"settings\": {} } }"
				// the rollover action of the policy needs to know the alias the indices are written through
				: string.IsNullOrEmpty(rolloverAlias)
					? $"{{ \"template\": {{ \"settings\": {{ \"index.lifecycle.name\": \"{ilmPolicy}\" }} }} }}"
					: $"{{ \"template\": {{ \"settings\": {{ \"index.lifecycle.name\": \"{ilmPolicy}\", \"index.lifecycle.rollover_alias\": \"{rolloverAlias}\" }} }} }}";
	}

	/// <summary> Registers the component templates of ECS, and the one that points the template at an ILM policy </summary>
	internal sealed class EcsComponentTemplatesStep(string unversionedName, Func<string?> getIlmPolicy, string? rolloverAlias = null) : BootstrapStep
	{
		public override string Name => "EcsComponentTemplates";

		public override IReadOnlyCollection<ContextKey> Requires { get; } = [BootstrapKeys.Inputs, BootstrapKeys.IsServerless];

		public override IReadOnlyCollection<ContextKey> Provides { get; } = [BootstrapKeys.ChannelHash, EcsBootstrapKeys.TemplateExists];

		public override async Task<StepOutcome> RunAsync(IngestContext context, CancellationToken ctx = default)
		{
			var ilmPolicy = getIlmPolicy();
			var inputs = context.Get(BootstrapKeys.Inputs);
			var serverless = context.Get(BootstrapKeys.IsServerless);
			var settingsName = EcsBootstrap.IlmSettingsName(inputs.TemplateName);
			var settingsBody = EcsBootstrap.IlmSettingsBody(ilmPolicy, serverless, rolloverAlias);

			var parts = new List<string>();
			foreach (var kv in IndexComponents.Components)
			{
				parts.Add(kv.Key);
				parts.Add(kv.Value);
			}
			parts.Add(settingsName);
			parts.Add(settingsBody);
			context.Set(BootstrapKeys.ChannelHash, HashedBulkUpdate.CreateHash(parts.ToArray()));

			if (await EcsBootstrap.EitherExistsAsync(context.Transport, inputs.TemplateName, unversionedName, ctx).ConfigureAwait(false))
			{
				// a step that provides keys does not skip: the template step after it sees the key and does
				context.Set(EcsBootstrapKeys.TemplateExists, true);
				return StepOutcome.Succeeded();
			}
			context.Set(EcsBootstrapKeys.TemplateExists, false);

			foreach (var kv in IndexComponents.Components)
			{
				if (await PutAsync(context, inputs, kv.Key, kv.Value, ctx).ConfigureAwait(false) is { } failure)
					return failure;
			}
			if (!string.IsNullOrEmpty(ilmPolicy) && await PutAsync(context, inputs, settingsName, settingsBody, ctx).ConfigureAwait(false) is { } ilmFailure)
				return ilmFailure;
			return StepOutcome.Succeeded();
		}

		private static async Task<StepOutcome?> PutAsync(IngestContext context, BootstrapInputs inputs, string name, string body, CancellationToken ctx)
		{
			var response = await context.Transport
				.RequestAsync<StringResponse>(HttpMethod.PUT, $"_component_template/{name}", PostData.String(body), cancellationToken: ctx)
				.ConfigureAwait(false);
			if (!response.ApiCallDetails.HasSuccessfulStatusCode && SyntheticSourceKeep.IsRejected(response))
			{
				// a cluster before the parameter existed refuses the mapping; "none" is what such a cluster does anyway, so the template without it is the same template
				response = await context.Transport
					.RequestAsync<StringResponse>(HttpMethod.PUT, $"_component_template/{name}", PostData.String(SyntheticSourceKeep.Strip(body)), cancellationToken: ctx)
					.ConfigureAwait(false);
			}
			if (response.ApiCallDetails.HasSuccessfulStatusCode)
				return null;
			var message = $"Failure to create component template `{name}` for {inputs.TemplateWildcard}: {response}";
			if (response.ApiCallDetails.HttpStatusCode is 401 or 403)
				message += $" Elasticsearch refused the request ({response.ApiCallDetails.HttpStatusCode}): these credentials cannot manage templates. If they are managed elsewhere, set BootstrapMethod.None on the channel options.";
			return Fail(message, response.ApiCallDetails.OriginalException);
		}
	}

	/// <summary> The <c>synthetic_source_keep</c> mapping parameter, which older Elasticsearch versions do not know </summary>
	internal static class SyntheticSourceKeep
	{
		private const string Parameter = "synthetic_source_keep";

		/// <summary> Whether the cluster answered that it does not know the parameter </summary>
		public static bool IsRejected(StringResponse response) =>
			response.ApiCallDetails.HttpStatusCode is 400 && response.Body?.Contains(Parameter, StringComparison.Ordinal) == true;

		/// <summary> The template with each <c>"synthetic_source_keep": "none"</c> left out, which is the default where the parameter exists </summary>
		public static string Strip(string template)
		{
			var node = JsonNode.Parse(template);
			Remove(node);
			return node?.ToJsonString() ?? template;
		}

		private static void Remove(JsonNode? node)
		{
			switch (node)
			{
				case JsonObject o:
					if (o.TryGetPropertyValue(Parameter, out var value) && value is JsonValue v && v.TryGetValue<string>(out var mode) && mode == "none")
						o.Remove(Parameter);
					foreach (var child in o.Select(kv => kv.Value).ToArray())
						Remove(child);
					break;
				case JsonArray a:
					foreach (var child in a)
						Remove(child);
					break;
			}
		}
	}

	/// <summary> Registers the index template of a data stream of ECS documents, unless one exists </summary>
	internal sealed class EcsDataStreamTemplateStep(Func<string?> getIlmPolicy) : DataStreamTemplateStep
	{
		public override string Name => "EcsDataStreamTemplate";

		public override IReadOnlyCollection<ContextKey> Requires { get; } = [BootstrapKeys.Inputs, BootstrapKeys.ChannelHash, EcsBootstrapKeys.TemplateExists];

		public override Task<StepOutcome> RunAsync(IngestContext context, CancellationToken ctx = default) =>
			context.Get(EcsBootstrapKeys.TemplateExists)
				? Task.FromResult(StepOutcome.Skipped("the index template exists already"))
				: base.RunAsync(context, ctx);

		protected override string BuildIndexTemplateBody(BootstrapInputs inputs, string channelHash)
		{
			var components = EcsBootstrap.ComposedOf(GetInferredComponentTemplates(inputs), getIlmPolicy(), EcsBootstrap.IlmSettingsName(inputs.TemplateName));
			return IndexTemplates.GetIndexTemplateForElasticsearchComposable(inputs.TemplateWildcard, components);
		}
	}

	/// <summary> Registers the index template of indices of ECS documents, unless one exists </summary>
	internal sealed class EcsIndexTemplateStep(Func<string?> getIlmPolicy) : IndexTemplateStep
	{
		public override string Name => "EcsIndexTemplate";

		public override IReadOnlyCollection<ContextKey> Requires { get; } = [BootstrapKeys.Inputs, BootstrapKeys.ChannelHash, EcsBootstrapKeys.TemplateExists];

		public override Task<StepOutcome> RunAsync(IngestContext context, CancellationToken ctx = default) =>
			context.Get(EcsBootstrapKeys.TemplateExists)
				? Task.FromResult(StepOutcome.Skipped("the index template exists already"))
				: base.RunAsync(context, ctx);

		protected override string BuildIndexTemplateBody(BootstrapInputs inputs, string channelHash)
		{
			var components = EcsBootstrap.ComposedOf([], getIlmPolicy(), EcsBootstrap.IlmSettingsName(inputs.TemplateName));
			var template = IndexTemplates.GetIndexTemplateForElasticsearchComposable(inputs.TemplateWildcard, components);
			// the template of ECS is one of a data stream: an index has no data_stream
			return template.Replace("\"data_stream\": {},", "");
		}
	}
}
