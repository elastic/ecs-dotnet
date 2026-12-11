// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using TUnit.Core.Interfaces;

[assembly: TUnit.Core.ParallelLimiter<SerialLimit>]

/// <summary> One test at a time </summary>
internal sealed class SerialLimit : IParallelLimit
{
	public int Limit => 1;
}
