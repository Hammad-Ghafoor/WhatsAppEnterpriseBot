using System.Net;
using Hangfire;
using Hangfire.SqlServer;
using Hangfire.States;
using Microsoft.EntityFrameworkCore;
using Polly;
using Polly.Extensions.Http;
using QuestPDF.Infrastructure;
using WhatsAppEnterpriseBot.Data;
using WhatsAppEnterpriseBot.Services.Background;
using WhatsAppEnterpriseBot.Services.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

const int dbContextPoolSize = 128;

builder.Services.AddDbContextPool<AppDbContext>(options =>
    options.UseSqlServer(connectionString, sqlServerOptions =>
    {
        sqlServerOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorNumbersToAdd: null);
        sqlServerOptions.CommandTimeout(15);
    }),
    poolSize: dbContextPoolSize);

builder.Services.AddHangfire(configuration => configuration
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(connectionString, new SqlServerStorageOptions
    {
        PrepareSchemaIfNecessary = true,
        CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
        SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
        QueuePollInterval = TimeSpan.Zero,
        UseRecommendedIsolationLevel = true,
        DisableGlobalLocks = true
    }));

builder.Services.AddHangfireServer();

GlobalJobFilters.Filters.Remove<AutomaticRetryAttribute>();
GlobalJobFilters.Filters.Add(new AutomaticRetryAttribute
{
    Attempts = 3,
    DelaysInSeconds = [10, 20, 40],
    OnAttemptsExceeded = AttemptsExceededAction.Fail
});

builder.Services.Configure<WhatsAppAppSettings>(
    builder.Configuration.GetSection(WhatsAppAppSettings.SectionName));

builder.Services.AddHttpClient<IWhatsAppGraphApiClient, WhatsAppGraphApiClient>((serviceProvider, client) =>
{
    var settings = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<WhatsAppAppSettings>>().Value;
    var apiVersion = string.IsNullOrWhiteSpace(settings.ApiVersion) ? "v19.0" : settings.ApiVersion.Trim('/');
    client.BaseAddress = new Uri($"https://graph.facebook.com/{apiVersion}/");
    client.Timeout = TimeSpan.FromSeconds(30);
})
.AddPolicyHandler(MetaGraphApiResiliencePolicies.CreateRetryPolicy());

builder.Services.AddSingleton<IWhatsAppSessionStore, InMemoryWhatsAppSessionStore>();
builder.Services.AddScoped<IWhatsAppMessageProcessor, WhatsAppMessageProcessor>();
builder.Services.AddScoped<IBulkProductProcessor, BulkProductProcessor>();
builder.Services.AddSingleton<IInvoiceDocumentEngine, InvoiceDocumentEngine>();
builder.Services.AddSingleton<IReportDocumentEngine, ReportDocumentEngine>();
builder.Services.AddControllers();

// Add services to the container.
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseHangfireDashboard("/hangfire");

app.MapControllers();

app.Run();
