// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System;
using System.IO;
using Elastic.Apm.SerilogEnricher;
using Elastic.CommonSchema.Serilog;
using Elastic.Serilog.Enrichers.Web;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace AspnetCoreExample
{
	public class Program
	{
		public static IConfiguration Configuration { get; } = new ConfigurationBuilder()
			.SetBasePath(Directory.GetCurrentDirectory())
			.AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
			.AddEnvironmentVariables()
			.Build();

		public static IHost BuildWebHost(string[] args) =>
			Host.CreateDefaultBuilder(args)
				.ConfigureWebHost(webBuilder =>
				{
					webBuilder
						.UseStartup<Startup>()
						.UseKestrel();
				})
				.UseSerilog((ctx, services, config) =>
				{
					config
						.ReadFrom.Configuration(ctx.Configuration)
						.Enrich.WithElasticApmCorrelationInfo()
						// the accessor is registered by services.AddHttpContextAccessor() in Startup
						.Enrich.WithEcsHttpContext(services.GetRequiredService<IHttpContextAccessor>());

					//config.WriteTo.Console(formatter);
					config.WriteTo.Async(a => a.Console(new EcsTextFormatter()));
				})
				.Build();

		public static void Main(string[] args)
		{
			Log.Logger = new LoggerConfiguration()
				.ReadFrom.Configuration(Configuration)
				.Enrich.WithProperty("App Name", "Example Elastic.CommonSchema.Serilog application with AspnetCore and Serilog")
				.CreateLogger();
			try
			{
				BuildWebHost(args).Run();
			}
			catch (Exception ex)
			{
				Log.Fatal(ex, "Host terminated unexpectedly");
			}
			finally
			{
				Log.CloseAndFlush();
			}
		}
	}
}
