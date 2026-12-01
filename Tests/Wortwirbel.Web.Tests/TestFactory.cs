using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Wortwirbel.Web.Tests;

/// <summary>Hosts the app with a <see cref="FakeTimeProvider" />, so tests can let a round run out without waiting.</summary>
public sealed class TestFactory : WebApplicationFactory<Program>
{
	public FakeTimeProvider Time { get; } = new();

	/// <summary>Connects by long polling, the transport the app falls back to on hosting without WebSockets.</summary>
	public async Task<TestPlayer> ConnectAsync()
	{
		var connection = new HubConnectionBuilder()
			.WithUrl(new Uri(Server.BaseAddress, "hub"), options =>
			{
				options.HttpMessageHandlerFactory = _ => Server.CreateHandler();
				options.Transports = HttpTransportType.LongPolling;
			})
			.AddJsonProtocol(options =>
				options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)))
			.Build();
		var player = new TestPlayer(connection);
		await connection.StartAsync();
		return player;
	}

	protected override void ConfigureWebHost(IWebHostBuilder builder) =>
		builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Time));
}
