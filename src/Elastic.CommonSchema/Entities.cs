// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text.Json.Serialization;
using Elastic.CommonSchema.Serialization;

namespace Elastic.CommonSchema;

// This file only contains manual additions to entities.
// These should be exceptions and not the norm.
// Most of the entities are generated under Entities.Generated.cs

[JsonConverter(typeof(LogEntityJsonConverter))]
public partial class Log { }

[JsonConverter(typeof(EcsEntityJsonConverter))]
public partial class Ecs { }
