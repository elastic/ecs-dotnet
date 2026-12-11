// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

namespace Elastic.CommonSchema.NLog;

internal class NlogEcsDocumentCreationOptions : IEcsDocumentCreationOptions
{
	public static NlogEcsDocumentCreationOptions Default { get; } = new();
	public bool IncludeHost { get; set; } = true;
	public bool IncludeProcess { get; set; } = false;
	public bool IncludeUser { get; set; } = false;
	public bool IncludeActivityData { get; set; } = false;
}
