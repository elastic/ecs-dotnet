# Elastic.Extensions.Logging.Common

Transitive dependency for `Elastic.Extensions.Logging` and `Elastic.Extensions.Logging.Console`.

Should not be installed directly.

It holds what both share: the `LogEvent` ECS document and the code that turns the state and the scopes of a log call into fields
(strings and other values become `labels.*`, numbers stay numbers in `metadata.*`, a value named like an ECS field sets that field).
See the README of [Elastic.Extensions.Logging](https://github.com/elastic/ecs-dotnet/blob/main/src/Elastic.Extensions.Logging/README.md) for the documents and the settings.
