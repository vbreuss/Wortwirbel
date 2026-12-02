using System.Text.Json;
using System.Text.Json.Serialization;
using Testably.Abstractions;
using Wortwirbel.Web.Game;
using Wortwirbel.Web.Hubs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<ITimeSystem>(new RealTimeSystem());
builder.Services.AddSingleton<RoomRegistry>();
builder.Services.AddSignalR().AddJsonProtocol(options =>
	options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
	OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache",
});
app.MapHub<GameHub>("/hub");

app.Run();
