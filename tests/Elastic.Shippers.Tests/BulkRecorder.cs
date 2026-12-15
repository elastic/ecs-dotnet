// Licensed to Elasticsearch B.V under one or more agreements.
// Elasticsearch B.V licenses this file to you under the Apache 2.0 License.
// See the LICENSE file in the project root for more information

using System.Text;
using Elastic.Transport;
using Elastic.Transport.Products.Elasticsearch;

namespace Elastic.Shippers.Tests;

/// <summary> Answers every request, and keeps the path and the body of the first bulk request </summary>
internal sealed class BulkRecorder : IRequestInvoker
{
	private readonly InMemoryRequestInvoker _ok = new(Encoding.UTF8.GetBytes("{\"errors\":false,\"items\":[{\"create\":{\"status\":201}}]}"), statusCode: 200);
	private readonly TaskCompletionSource<string> _request = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public ResponseFactory ResponseFactory => _ok.ResponseFactory;

	/// <summary> The method and path of every request, bulk or not </summary>
	public List<string> Requests { get; } = [];

	/// <summary> The path, and the body, of the first bulk request </summary>
	public Task<string> Request() => _request.Task.WaitAsync(TimeSpan.FromSeconds(20));

	public TResponse Request<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData)
		where TResponse : TransportResponse, new()
	{
		lock (Requests)
			Requests.Add(endpoint.Method + " " + endpoint.Uri.AbsolutePath);
		if (postData is not null && endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
		{
			using var stream = new MemoryStream();
			postData.Write(stream, boundConfiguration.ConnectionSettings, false);
			_request.TrySetResult(endpoint.Uri.PathAndQuery + "\n" + Encoding.UTF8.GetString(stream.ToArray()));
		}
		return _ok.Request<TResponse>(endpoint, boundConfiguration, postData);
	}

	public async Task<TResponse> RequestAsync<TResponse>(Endpoint endpoint, BoundConfiguration boundConfiguration, PostData? postData, CancellationToken cancellationToken)
		where TResponse : TransportResponse, new()
	{
		lock (Requests)
			Requests.Add(endpoint.Method + " " + endpoint.Uri.AbsolutePath);
		if (postData is not null && endpoint.Uri.AbsolutePath.Contains("_bulk", StringComparison.Ordinal))
		{
			using var stream = new MemoryStream();
			await postData.WriteAsync(stream, boundConfiguration.ConnectionSettings, false, cancellationToken).ConfigureAwait(false);
			_request.TrySetResult(endpoint.Uri.PathAndQuery + "\n" + Encoding.UTF8.GetString(stream.ToArray()));
		}
		return await _ok.RequestAsync<TResponse>(endpoint, boundConfiguration, postData, cancellationToken).ConfigureAwait(false);
	}

	public void Dispose() { }
}
