# Elastic.Serilog.Enrichers.Web

Adds extension methods for ASP.NET Core to enrich emitted ECS data with important HTTP information.

```csharp
services.AddHttpContextAccessor();

// ...

.UseSerilog((ctx, services, config) =>
{
  config
    .Enrich.WithEcsHttpContext(services.GetRequiredService<IHttpContextAccessor>());
})
```

`AddHttpContextAccessor()` registers the accessor; `UseSerilog` passes in the services to resolve it from.