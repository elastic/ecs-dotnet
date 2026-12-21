// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Text.Json.Serialization;
using BenchmarkDotNet.Mathematics;

namespace Elastic.CommonSchema.BenchmarkDotNetExporter.Domain
{
	/// <summary></summary>
	public class BenchmarkData
	{
		/// <summary></summary>
		[JsonConstructor]
		public BenchmarkData() { }

		/// <summary></summary>
		public BenchmarkData(Statistics statistics, bool success)
		{
			Success = success;
			if (statistics == null)
				return;

			N = statistics.N;
			Min = statistics.Min;
			LowerFence = statistics.LowerFence;
			Q1 = statistics.Q1;
			Median = statistics.Median;
			Mean = statistics.Mean;
			Q3 = statistics.Q3;
			UpperFence = statistics.UpperFence;
			Max = statistics.Max;
			InterquartileRange = statistics.InterquartileRange;
			LowerOutliers = statistics.LowerOutliers;
			UpperOutliers = statistics.UpperOutliers;
			AllOutliers = statistics.AllOutliers;
			StandardError = statistics.StandardError;
			Variance = statistics.Variance;
			StandardDeviation = statistics.StandardDeviation;
			Skewness = statistics.Skewness;
			Kurtosis = statistics.Kurtosis;
			Percentiles = new Percentiles(statistics.Percentiles);
		}

		/// <summary></summary>
		[JsonPropertyName("success"), JsonIgnore(Condition = JsonIgnoreCondition.Never), DataMember(Name = "success"), JsonInclude]
		public bool Success { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("all_outliers"), DataMember(Name = "all_outliers"), JsonInclude]
		public double[] AllOutliers { get; internal set; }

		/// <summary>
		/// The columns of the BenchmarkDotNet summary table that were asked for, by header, as BenchmarkDotNet formats them for the table
		/// (<c>"1.234 us"</c>). Only set with <see cref="ElasticsearchBenchmarkExporterOptions.IncludeAllColumns"/> or <see cref="ElasticsearchBenchmarkExporterOptions.IncludeColumns"/>.
		/// A dot in a header is written as an underscore, since Elasticsearch reads a dot in a field name as an object.
		/// </summary>
		[JsonPropertyName("columns"), DataMember(Name = "columns"), JsonInclude]
		public Dictionary<string, string> Columns { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("confidence_interval"), DataMember(Name = "confidence_interval"), JsonInclude]
		public BenchmarkConfidence ConfidenceInterval { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("interquartile_range"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "interquartile_range"), JsonInclude]
		public double InterquartileRange { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("kurtosis"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "kurtosis"), JsonInclude]
		public double Kurtosis { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("lower_fence"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "lower_fence"), JsonInclude]
		public double LowerFence { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("lower_outliers"), DataMember(Name = "lower_outliers"), JsonInclude]
		public double[] LowerOutliers { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("max"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "max"), JsonInclude]
		public double Max { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("mean"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "mean"), JsonInclude]
		public double Mean { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("median"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "median"), JsonInclude]
		public double Median { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("memory"), DataMember(Name = "memory"), JsonInclude]
		public BenchmarkGcStats Memory { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("min"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "min"), JsonInclude]
		public double Min { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("n"), DataMember(Name = "n"), JsonInclude]
		public int N { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("percentiles"), DataMember(Name = "percentiles"), JsonInclude]
		public Percentiles Percentiles { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("q1"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "q1"), JsonInclude]
		public double Q1 { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("q3"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "q3"), JsonInclude]
		public double Q3 { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("skewness"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "skewness"), JsonInclude]
		public double Skewness { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("standard_deviation"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "standard_deviation"), JsonInclude]
		public double StandardDeviation { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("standard_error"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "standard_error"), JsonInclude]
		public double StandardError { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("upper_fence"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "upper_fence"), JsonInclude]
		public double UpperFence { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("upper_outliers"), DataMember(Name = "upper_outliers"), JsonInclude]
		public double[] UpperOutliers { get; internal set; }

		/// <summary></summary>
		[JsonPropertyName("variance"), JsonConverter(typeof(FiniteDoubleJsonConverter)), DataMember(Name = "variance"), JsonInclude]
		public double Variance { get; internal set; }
	}
}
