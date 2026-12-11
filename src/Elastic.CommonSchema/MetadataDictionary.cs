// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Collections.Generic;
using System.Text.Json.Serialization;
using Elastic.CommonSchema.Serialization;

namespace Elastic.CommonSchema;

/// <summary>
/// A regular <see cref="Dictionary{TKey,TValue}"/> implementation that takes special care to not fail on (de)serialization
/// and preserving the failures
/// </summary>
[JsonConverter(typeof(MetadataDictionaryConverter))]
public class MetadataDictionary : Dictionary<string, object?>
{

}
