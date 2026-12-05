using DotNetEnv;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Amazon.Runtime;
using Amazon.S3;
using MudBlazor.Services;
using Recruiting.Background;
using Recruiting.Components;
using Recruiting.Interfaces;
using Recruiting.Models;
using Recruiting.Options;
using Recruiting.Seeders;
using Recruiting.Services;

// Поиск .env вверх по дереву папок
Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMudServices();

var dpKeysPath = Environment.GetEnvironmentVariable("DATA_PROTECTION_KEYS_PATH")
    ?? Path.Combine(builder.Environment.ContentRootPath, "dpkeys");
Directory.CreateDirectory(dpKeysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dpKeysPath))
    .SetApplicationName("RecruitFlow");



var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<DataBaseContext>(options =>
{
    options.UseNpgsql(connectionString);
    options.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
});





builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.AddSingleton<IAmazonS3>(sp =>
{
    var options = builder.Configuration.GetSection(StorageOptions.SectionName).Get<StorageOptions>() ?? new();
    var serviceUrl = string.IsNullOrWhiteSpace(options.ServiceUrl) ? "http://localhost:3900" : options.ServiceUrl;
    var config = new AmazonS3Config
    {
        ServiceURL = serviceUrl,
        ForcePathStyle = true,
        AuthenticationRegion = options.Region
    };
    return new AmazonS3Client(new BasicAWSCredentials(options.AccessKey, options.SecretKey), config);
});

// Сервисы ASP.NET Core и Blazor
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents();
builder.Services.AddControllers();
builder.Services.AddHttpContextAccessor();

// Регистрация сервисов приложения
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IVacancyService, VacancyService>();
builder.Services.AddScoped<IDictionaryService, DictionaryService>();
builder.Services.AddScoped<ICandidateService, CandidateService>();
builder.Services.AddScoped<IApplicationService, ApplicationService>();
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.AddSingleton<IRabbitMqPublisher, RabbitMqPublisher>();
builder.Services.AddScoped<IStorageService, GarageStorageService>();
builder.Services.AddScoped<IResumeService, ResumeService>();
builder.Services.AddScoped<IUserSettingsService, UserSettingsService>();

builder.Services.AddScoped<IActivityLogService, ActivityLogService>();
builder.Services.AddHttpClient<IHhService, HhService>(client =>
{
    client.BaseAddress = new Uri("https://api.hh.ru/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("RecruitFlow/1.0 (support@recruitflow.ru)");
    client.DefaultRequestHeaders.TryAddWithoutValidation("HH-User-Agent", "RecruitFlow/1.0 (support@recruitflow.ru)");
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddSingleton<IPdfTextExtractor, PdfTextExtractor>();
builder.Services.Configure<NlpOptions>(builder.Configuration.GetSection(NlpOptions.SectionName));
builder.Services.Configure<HhOptions>(builder.Configuration.GetSection(HhOptions.SectionName));
builder.Services.AddHttpClient<INlpService, NlpService>((sp, client) =>
{
    var options = builder.Configuration.GetSection(NlpOptions.SectionName).Get<NlpOptions>() ?? new();
    var baseUrl = string.IsNullOrWhiteSpace(options.BaseUrl) ? "http://localhost:8000" : options.BaseUrl;
    client.BaseAddress = new Uri(baseUrl);
    client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
});

// Воркеры
builder.Services.AddHostedService<ResumeParsingWorker>();

// Настройка Cookie - аутентификации
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
    {
        options.Cookie.Name = "Recruiting.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(14);
        options.SlidingExpiration = true;
        // Важно для API: отдавать 401 и 403 вместо редиректа на страницу входа
        options.Events.OnRedirectToLogin = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }
            context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();

var swaggerEnabled = builder.Configuration.GetValue<bool>("Swagger:Enabled");
if (swaggerEnabled)
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen(options =>
    {
        options.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
        {
            Title = "Recruiting API",
            Version = "v1",
            Description = "API системы автоматизации рекрутинга"
        });
    });
}

var app = builder.Build();

// Конфигурация HTTP конвейера
if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
    if (swaggerEnabled) { app.UseSwagger(); }
    if (swaggerEnabled) { app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Recruiting API v1");
        c.RoutePrefix = "swagger";
    }); }
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
if (!app.Environment.IsDevelopment() && app.Urls.Any(u => u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
{
    app.UseHttpsRedirection();
}

app.UseAntiforgery();

// Статика Blazor
app.UseStaticFiles();
app.MapStaticAssets();

app.UseAuthentication();
app.UseAuthorization();

// Маппинг контроллеров API(/api/auth/...)
app.MapControllers();

// Blazor WebAssembly хостинг
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(Recruiting.Client.Components._Imports).Assembly);

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DataBaseContext>();
    await db.Database.MigrateAsync();
}

await DictionarySeeder.SeedAsync(app.Services);

app.Run();
