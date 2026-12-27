using System.Security.Claims;
using System.Text;
using Duet.Server.Admin;
using Duet.Server.Auth;
using Duet.Server.Chat;
using Duet.Server.Configuration;
using Duet.Server.PairFeatures;
using Duet.Server.Cycle;
using Duet.Server.Data;
using Duet.Server.Endpoints;
using Duet.Server.Hubs;
using Duet.Server.Jobs;
using Duet.Server.Pairing;
using Duet.Server.Planner;
using Duet.Server.Storage;
using Duet.Shared.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Quartz;
using Serilog;
using Serilog.Events;

// Модульный монолит Duet в режиме Windows-службы.
var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json"), optional: true, reloadOnChange: false);
builder.Configuration.AddUserSecrets<Program>();
builder.Configuration.AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.Secrets.json"), optional: true, reloadOnChange: false);
builder.Host.UseWindowsService();

var logPath = builder.Configuration.GetValue<string>("Serilog:LogPath")
    ?? Path.Combine(AppContext.BaseDirectory, "Logs", "duet-.log");

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File(logPath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30)
    .CreateLogger();

builder.Host.UseSerilog();

var connectionString = builder.Configuration.GetConnectionString("Duet")
    ?? Environment.GetEnvironmentVariable("DUET_DB_CONNECTION");
var signingKey = builder.Configuration["Duet:JwtSigningKey"]
    ?? Environment.GetEnvironmentVariable("DUET_JWT_SIGNING_KEY");

if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Не задана ConnectionStrings:Duet (user-secrets или DUET_DB_CONNECTION).");
if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
    throw new InvalidOperationException("Не задан или слишком короткий Duet:JwtSigningKey (>= 32 байт, user-secrets/env).");

builder.Services.AddDbContext<DuetDbContext>(options =>
    options
        .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(typeof(DuetDbContext).Assembly.FullName))
        .UseSnakeCaseNamingConvention());

builder.Services.Configure<DuetOptions>(builder.Configuration.GetSection(DuetOptions.SectionName));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));

// Кеш превью в RAM (1–2 ГБ по конфигу); NTFS-сжатие медиа-папок не используется.
var cacheMb = builder.Configuration.GetValue("Storage:PreviewCacheMb", 1536);
builder.Services.AddMemoryCache(options => options.SizeLimit = cacheMb * 1024L * 1024L);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = "duet",
            ValidateAudience = true,
            ValidAudience = "duet-clients",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimTypes.NameIdentifier
        };
        // SignalR через WebSockets не может передавать Authorization header -> access_token в query.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var access = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(access) && context.Request.Path.StartsWithSegments(ApiRoutes.Hub))
                    context.Token = access;
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
    options.AddPolicy("owner", policy => policy.RequireRole(UserRole.Owner.ToString())));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("setup", o => { o.PermitLimit = 3; o.Window = TimeSpan.FromMinutes(15); });
    options.AddFixedWindowLimiter("login", o => { o.PermitLimit = 10; o.Window = TimeSpan.FromMinutes(15); });
    options.AddFixedWindowLimiter("invite", o => { o.PermitLimit = 20; o.Window = TimeSpan.FromMinutes(15); });
});

builder.Services.AddSignalR();
builder.Services.AddHttpClient("fcm");
builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<InviteService>();
builder.Services.AddScoped<TaskService>();
builder.Services.AddScoped<EventService>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<CycleService>();
builder.Services.AddScoped<SmartService>();
builder.Services.AddScoped<MediaService>();
builder.Services.AddScoped<BackupService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<CoupleFeaturesService>();
builder.Services.AddScoped<BudgetService>();
builder.Services.AddScoped<IPushSender, FcmPushSender>();
builder.Services.AddScoped<FcmPushSender>();

builder.Services.AddScoped<SetupValidator>();
builder.Services.AddScoped<LoginValidator>();
builder.Services.AddScoped<RefreshValidator>();
builder.Services.AddScoped<PairAcceptValidator>();
builder.Services.AddScoped<ChangePasswordValidator>();
builder.Services.AddScoped<TaskUpsertValidator>();
builder.Services.AddScoped<EventUpsertValidator>();
builder.Services.AddScoped<MessageUpsertValidator>();
builder.Services.AddScoped<MessageEditValidator>();
builder.Services.AddScoped<ReactionUpsertValidator>();
builder.Services.AddScoped<PinValidator>();
builder.Services.AddScoped<CycleProfileUpsertValidator>();
builder.Services.AddScoped<CycleEntryUpsertValidator>();
builder.Services.AddScoped<CycleShareUpsertValidator>();
builder.Services.AddScoped<UploadInitValidator>();
builder.Services.AddScoped<AdminQuotaUpdateValidator>();
builder.Services.AddScoped<AdminBackupScheduleValidator>();
builder.Services.AddScoped<AdminBroadcastPushValidator>();
builder.Services.AddScoped<SharedListUpsertValidator>();
builder.Services.AddScoped<SharedListItemCreateValidator>();
builder.Services.AddScoped<SharedListItemUpdateValidator>();
builder.Services.AddScoped<HugCreateValidator>();
builder.Services.AddScoped<YearCapsuleCreateValidator>();
builder.Services.AddScoped<ExpenseCreateValidator>();

builder.Services.AddQuartz(q =>
{
    q.ScheduleJob("duet-nightly-cleanup", DuetJobs.NightlyCleanupAsync,
        t => t.StartNow().WithSchedule(CronScheduleBuilder.Create("0 15 3 * * ?").InTimeZone(TimeZoneInfo.Utc)));
    q.ScheduleJob("duet-hourly-backup", DuetJobs.HourlyBackupAsync,
        t => t.StartNow().WithSchedule(CronScheduleBuilder.Create("0 45 * * * ?").InTimeZone(TimeZoneInfo.Utc)));
    q.ScheduleJob("duet-weekly-digest", DuetJobs.WeeklyDigestAsync,
        t => t.StartAt(DateTimeOffset.UtcNow.AddSeconds(5))
            .WithSchedule(CronScheduleBuilder.Create("0 0 9 ? * MON").InTimeZone(TimeZoneInfo.Utc)));
});
builder.Services.AddQuartzHostedService(o => o.WaitForJobsToComplete = false);

builder.Services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
builder.Services.AddProblemDetails();
var swaggerEnabled = builder.Configuration.GetValue("Duet:EnableSwagger", false);
if (swaggerEnabled)
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();
}
builder.Services.AddHealthChecks();

var app = builder.Build();

// Некорректный JSON в теле запроса — это 400, а не 500.
app.Use(async (context, next) =>
{
    try { await next(); }
    catch (BadHttpRequestException ex)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new
        {
            code = "validation_failed",
            detail = "Некорректный JSON в запросе."
        });
        Log.Warning(ex, "Отклонён некорректный запрос: {Path}", context.Request.Path);
    }
});
app.UseExceptionHandler();
app.UseHsts();
app.Use(async (context, next) =>
{
    // Ф7: базовые заголовки безопасности; контент никогда не отдаётся в iframe.
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    await next();
});
app.UseSerilogRequestLogging();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (swaggerEnabled)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapHealthChecks("/health");
app.MapHub<DuetHub>(ApiRoutes.Hub);
app.MapAuthEndpoints();
app.MapPairingEndpoints();
app.MapPlannerEndpoints();
app.MapChatEndpoints();
app.MapCycleEndpoints();
app.MapMediaEndpoints();
app.MapSyncEndpoints();
app.MapAdminEndpoints();
app.MapCoupleFeaturesEndpoints();
app.MapBudgetEndpoints();

await app.RunAsync();
