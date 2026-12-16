using System.Globalization;
using CasaOSMon.Components;
using CasaOSMon.Monitoring;
using CasaOSMon.Monitoring.Docker;
using CasaOSMon.Movies;
using CasaOSMon.Spotify;

// Usado pelo HEALTHCHECK do Docker (a imagem não tem curl): consulta /healthz e sai.
if (args.Contains("--healthcheck"))
{
    var port = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS")?.Split(';')[0] ?? "8080";
    try
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        var response = await http.GetAsync($"http://127.0.0.1:{port}/healthz");
        return response.IsSuccessStatusCode ? 0 : 1;
    }
    catch
    {
        return 1;
    }
}

// Números no formato brasileiro (45,9 GB). O container não define idioma, então fixa aqui.
try
{
    CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture =
        CultureInfo.GetCultureInfo("pt-BR");
}
catch (CultureNotFoundException)
{
    // Imagem sem ICU (modo invariante): segue com o formato padrão.
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Monitoramento
var monitorSection = builder.Configuration.GetSection(MonitorOptions.Section);
var monitorOptions = monitorSection.Get<MonitorOptions>() ?? new MonitorOptions();
var procAvailable = File.Exists(Path.Combine(monitorOptions.ProcPath, "stat"));
var simulate = monitorOptions.Simulate ?? !procAvailable;

builder.Services.Configure<MonitorOptions>(monitorSection);
builder.Services.AddSingleton<MetricsStore>();
if (simulate)
{
    builder.Services.AddSingleton<IMetricsReader, SimulatedMetricsReader>();
    builder.Services.AddSingleton<INasReader, SimulatedNasReader>();
    builder.Services.AddSingleton<IDockerReader, SimulatedDockerReader>();
}
else
{
    builder.Services.AddSingleton<IMetricsReader, LinuxMetricsReader>();
    builder.Services.AddSingleton<INasReader, NasReader>();
    builder.Services.AddSingleton<IDockerReader, DockerApiReader>();
}
builder.Services.AddHttpClient(DockerApiReader.HttpClientName, client =>
{
    var docker = monitorOptions.Docker;
    if (Uri.TryCreate(docker.Url.TrimEnd('/') + "/", UriKind.Absolute, out var uri)) client.BaseAddress = uri;
    client.Timeout = TimeSpan.FromSeconds(Math.Max(1, docker.TimeoutSeconds));
});
// Spotify: sem Client ID no modo simulado, usa o player de demonstração para dar para ver a tela.
builder.Services.AddHttpClient(SpotifyService.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(10));
if (simulate && string.IsNullOrWhiteSpace(monitorOptions.Spotify.ClientId))
{
    builder.Services.AddSingleton<ISpotifyPlayer, DemoSpotifyPlayer>();
}
else
{
    builder.Services.AddSingleton<SpotifyService>();
    builder.Services.AddSingleton<ISpotifyPlayer>(sp => sp.GetRequiredService<SpotifyService>());
    builder.Services.AddHostedService(sp => sp.GetRequiredService<SpotifyService>());
}

// Filmes (TMDB): sem token fica desligado, exceto no modo simulado, que mostra filmes de demonstração.
builder.Services.AddHttpClient(MoviesService.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton(sp => ActivatorUtilities.CreateInstance<MoviesService>(sp, simulate));
builder.Services.AddHostedService(sp => sp.GetRequiredService<MoviesService>());

builder.Services.AddHostedService<MetricsCollector>();
builder.Services.AddHostedService<NasMonitor>();
builder.Services.AddHostedService<DockerMonitor>();

var app = builder.Build();

if (simulate)
{
    app.Logger.LogWarning("Usando dados SIMULADOS ({ProcPath}/stat {Status}).", monitorOptions.ProcPath,
        procAvailable ? "existe, mas Simulate=true" : "não encontrado");
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

// Sem HTTPS/HSTS: o app roda em HTTP na rede local (ou atrás de VPN / proxy reverso).

app.UseAntiforgery();

app.MapGet("/healthz", (MetricsStore store) =>
    store.Latest is { } s && DateTimeOffset.Now - s.Timestamp < TimeSpan.FromMinutes(1)
        ? Results.Ok(new { status = "ok", lastReading = s.Timestamp })
        : Results.Problem("Sem leituras recentes", statusCode: 503));

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
return 0;
