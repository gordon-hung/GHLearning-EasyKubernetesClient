using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using GHLearning.KubernetesClientSample.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GHLearning.KubernetesClientSample.InfrastructureTests;

/// <summary>
/// A stand-in for the Kubernetes API server on a random loopback port. The generated kubeconfig only knows this
/// address, so the kubeconfig and clusters of the current user are never touched.
/// </summary>
public sealed class FakeKubernetesApi : IAsyncLifetime
{
	private readonly string _kubeconfigPath = Path.Combine(Path.GetTempPath(), $"kubeconfig-{Guid.NewGuid():N}.yaml");
	private readonly ConcurrentDictionary<string, Queue<(int Status, string Body)>> _responses = new();
	private WebApplication? _app;
	private ServiceProvider? _services;

	public ConcurrentQueue<(string Request, JsonNode? Body)> Requests { get; } = new();

	public IKubernetesClient Client => _services!.GetRequiredService<IKubernetesClient>();

	/// <summary>Queues a response; the last one queued for a request keeps being returned.</summary>
	public FakeKubernetesApi Respond(string request, int status, string body)
	{
		_responses.GetOrAdd(request, _ => new()).Enqueue((status, body));
		return this;
	}

	public async Task InitializeAsync()
	{
		var builder = WebApplication.CreateSlimBuilder();
		builder.Logging.ClearProviders();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		_app = builder.Build();
		_app.Run(HandleAsync);
		await _app.StartAsync().ConfigureAwait(false);

		await File.WriteAllTextAsync(_kubeconfigPath, $$"""
			apiVersion: v1
			kind: Config
			current-context: other
			clusters:
			- name: fake
			  cluster:
			    server: {{_app.Urls.Single()}}
			contexts:
			- name: fake
			  context:
			    cluster: fake
			    user: fake
			users:
			- name: fake
			  user:
			    username: fake
			    password: fake
			""").ConfigureAwait(false);

		_services = new ServiceCollection()
			.AddInfrastructure((options, _) =>
			{
				options.KubeconfigPath = _kubeconfigPath;
				options.CurrentContext = "fake";
			})
			.BuildServiceProvider();
	}

	public async Task DisposeAsync()
	{
		await _services!.DisposeAsync().ConfigureAwait(false);
		await _app!.DisposeAsync().ConfigureAwait(false);
		File.Delete(_kubeconfigPath);
	}

	private async Task HandleAsync(HttpContext context)
	{
		var request = $"{context.Request.Method} {context.Request.Path.Value!.TrimEnd('/')}";
		using var reader = new StreamReader(context.Request.Body);
		var body = await reader.ReadToEndAsync().ConfigureAwait(false);
		Requests.Enqueue((request, body.Length == 0 ? null : JsonNode.Parse(body)));

		var (status, content) = _responses.TryGetValue(request, out var queue)
			? queue.Count > 1 ? queue.Dequeue() : queue.Peek()
			: (StatusCodes.Status404NotFound, "{}");
		context.Response.StatusCode = status;
		context.Response.ContentType = "application/json";
		await context.Response.WriteAsync(content).ConfigureAwait(false);
	}
}
