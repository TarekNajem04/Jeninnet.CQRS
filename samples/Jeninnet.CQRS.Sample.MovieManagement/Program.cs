//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents();

builder.Services.AddCqrs();
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddCqrsValidationBehavior();
builder.Services.AddCqrsHealthChecks();

builder.Services.AddScoped<IValidator<CreateMovieCommand>, CreateMovieCommandValidator>();
builder.Services.AddScoped<IValidator<UpdateMovieCommand>, UpdateMovieCommandValidator>();
builder.Services.AddScoped<IValidator<CreateActorCommand>, CreateActorCommandValidator>();
builder.Services.AddScoped<IValidator<CreateLanguageCommand>, CreateLanguageCommandValidator>();

var sqlServer = builder.Configuration.GetConnectionString("SqlServer");

if(!string.IsNullOrWhiteSpace(sqlServer)) {
    builder.Services.AddDbContextFactory<MovieDbContext>(options => options.UseSqlServer(sqlServer));
} else {
    var databasePath = Path.Combine(builder.Environment.ContentRootPath, "moviemanagement.db");
    builder.Services.AddDbContextFactory<MovieDbContext>(options => options.UseSqlite($"Data Source={databasePath}"));
}

var contentRoot = Path.Combine(builder.Environment.ContentRootPath, "content");
builder.Services.AddLocalization(options => options.DefaultCulture = "en");
builder.Services.AddJsonLocalizationProviders(contentRoot, "Localization");

// The sample uses IMessageLocalizer only. The ASP.NET Core IStringLocalizer bridge requires a
// resource-set store, which this sample does not need; remove it so DI validation stays clean.
builder.Services.RemoveAll<IStringLocalizerFactory>();
builder.Services.RemoveAll(typeof(IStringLocalizer<>));
builder.Services.AddScoped<CultureState>();
builder.Services.AddScoped<UiText>();

builder.Services.AddJeninFontAwesome();
builder.Services.AddOpenApi();

var app = builder.Build();

app.Use(async (context, next) => {
    var requested = context.Request.Cookies["culture"];
    var culture = LanguageCodes.IsValid(requested) ? LanguageCodes.Normalize(requested) : "en";
    var info = CultureInfo.GetCultureInfo(culture);

    CultureInfo.CurrentCulture = info;
    CultureInfo.CurrentUICulture = info;
    context.RequestServices.GetRequiredService<CultureState>().Culture = info;

    await next(context).ConfigureAwait(false);
});

app.UseStaticFiles();
app.UseAntiforgery();

app.MapOpenApi();
app.MapHealthChecks("/health");

app.MapCqrsCommand<CreateMovieCommand, Guid>("/api/movies");
app.MapCqrsQuery<GetMoviesQuery, IReadOnlyList<MovieDto>>("/api/movies");
app.MapCqrsQuery<GetMovieByIdQuery, MovieDto?>("/api/movies/{id}");
app.MapCqrsCommand<UpdateMovieCommand>("/api/movies/{id}", "PUT");
app.MapCqrsCommand<SoftDeleteMovieCommand>("/api/movies/{id}", "DELETE");
app.MapCqrsCommand<AddActorsToMovieCommand>("/api/movies/{movieId}/actors", "POST");
app.MapCqrsCommand<RemoveActorsFromMovieCommand>("/api/movies/{movieId}/actors", "DELETE");

app.MapCqrsCommand<CreateActorCommand, Guid>("/api/actors");
app.MapCqrsQuery<GetActorsQuery, IReadOnlyList<ActorDto>>("/api/actors");
app.MapCqrsCommand<UpdateActorCommand>("/api/actors/{id}", "PUT");
app.MapCqrsCommand<SoftDeleteActorCommand>("/api/actors/{id}", "DELETE");

app.MapCqrsCommand<CreateLanguageCommand, Guid>("/api/languages");
app.MapCqrsQuery<GetLanguagesQuery, IReadOnlyList<LanguageDto>>("/api/languages");
app.MapCqrsCommand<SetCurrentLanguageCommand>("/api/languages/{id}/current", "PUT");

app.MapGet("/api/posters", async (
    string? languageCode,
    ICqrsBroker broker,
    IWebHostEnvironment environment,
    CancellationToken cancellationToken) => {
        var root = Path.Combine(environment.WebRootPath ?? environment.ContentRootPath, "posters");
        var matches = await broker.DispatchAsync<ScanMoviePostersQuery, IReadOnlyList<PosterMatch>>(
            new ScanMoviePostersQuery(root, languageCode),
            cancellationToken).ConfigureAwait(false);

        return Results.Ok(matches);
    });

app.MapGet("/culture/{culture}", (string culture, string? returnUrl, HttpContext context) => {
    if(!LanguageCodes.IsValid(culture)) {
        return Results.BadRequest("Use a two-to-five-letter culture code.");
    }

    context.Response.Cookies.Append("culture", LanguageCodes.Normalize(culture), new CookieOptions {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        IsEssential = true
    });

    return Results.LocalRedirect(string.IsNullOrWhiteSpace(returnUrl) ? "/" : returnUrl);
});

app.MapJeninFontAwesomeAssets(options => {
    // Self-hosted webfont assets keep the sample working offline and avoid a CDN dependency.
    // The files and their license live under wwwroot/fontawesome.
    options.AssetMode = FontAwesomeAssetMode.Webfont;
    options.StyleSheetUrl = "/fontawesome/css/all.min.css";
    options.JavaScriptUrl = null;
});
app.MapRazorComponents<App>()
   .AddInteractiveServerRenderMode();

await using(var scope = app.Services.CreateAsyncScope()) {
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<MovieDbContext>>();
    await using var db = await factory.CreateDbContextAsync().ConfigureAwait(false);
    await db.Database.EnsureCreatedAsync().ConfigureAwait(false);
    await MovieSeed.SeedAsync(db).ConfigureAwait(false);
}

await app.RunAsync();
