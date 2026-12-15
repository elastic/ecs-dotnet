// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;

namespace Elastic.Extensions.Logging.Options
{
	/// <summary>
	/// Provides options to configure the naming of the index name to write too.
	/// </summary>
	public class IndexNameOptions
	{
		/// <summary>
		/// Gets or sets the format string for the Elastic search index. The current <c>DateTimeOffset</c> is passed as parameter
		/// 0.
		/// </summary>
		public string Format { get; set; } = "dotnet-{0:yyyy.MM.dd}";

		/// <summary>
		/// Gets or sets the offset to use for the index <c>DateTimeOffset</c>. Default value is null, which uses the system local
		/// offset. Use "00:00" for UTC.
		/// </summary>
		public TimeSpan? IndexOffset { get; set; }

		/// <summary>
		/// <see cref="Format"/> is the write alias of the indices, a name as it is: documents are written to the alias and Elasticsearch rolls the index over.
		/// The alias and its first index (<c>&lt;alias&gt;-000001</c> with <c>is_write_index</c>) have to exist, the logger does not create them.
		/// </summary>
		public bool IsWriteAlias { get; set; }
	}
}
