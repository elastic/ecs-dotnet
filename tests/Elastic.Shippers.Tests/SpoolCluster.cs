// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using Elastic.Transport;

namespace Elastic.Shippers.Tests;

/// <summary> Answers every bulk with a status, and keeps the bodies </summary>
internal sealed class SpoolCluster(int status) : IRequestInvoker
{
	private readonly InMemoryRequestInvoker _answer = new(Encoding.UTF8.GetBytes(
		status == 200 ? "{\"errors\":false,\"items\":[{\"create\":{\"status\":201}}]}" : "{}"), statusCode: status);

	private readonly List<string> _bodies = [];
	private readonly SemaphoreSlim _seen = new(0);

	public ResponseFactory ResponseFactory => _answer.ResponseFactory;

	public Task FirstBulk() => _seen.WaitAsync();

	/// <summary> The bodies of the bulk requests, once the events in them together are at least <paramref name="count"/>; the test timeout ends a wait that never does </summary>
	public async Task<string> BulkBodies(int count)
	{
		while (true)
		{
			string all;
			lock (_bodies) all = string.Join("\n", _bodies);
			if (all.Split("\"create\"").Length - 1 >= count)
				return all;
			await _seen.WaitAsync();
		}
	}

	public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
		where TResponse : TransportResponse, new() =>
		RequestAsync<TResponse>(endpoint, boundConfiguration, postData, default).GetAwaiter().GetResult();

	public async Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
		where TResponse : TransportResponse, new()
	{
		if (postData is not null && endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
		{
			using var stream = new MemoryStream();
			await postData.WriteAsync(stream, boundConfiguration.ConnectionSettings, false, cancellationToken).ConfigureAwait(false);
			lock (_bodies) _bodies.Add(Encoding.UTF8.GetString(stream.ToArray()));
			_seen.Release();
		}
		return await _answer.RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken).ConfigureAwait(false);
	}

	public void Dispose() { }
}
