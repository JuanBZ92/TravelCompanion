using Microsoft.EntityFrameworkCore;
using TravelCompanion.Api.Data;
using TravelCompanion.Notifications.Worker;
using TravelCompanion.Notifications.Worker.Options;
using TravelCompanion.Notifications.Worker.Services;

var builder = Host.CreateApplicationBuilder(args);
if (builder.Environment.IsEnvironment("InternalBeta") || builder.Configuration.GetSection("BetaTesting").Exists()
    || builder.Configuration.GetValue<bool>("InternalTesting:Enabled"))
    throw new InvalidOperationException("Notification delivery is disabled in isolated test environments.");
builder.Services.Configure<NotificationWorkerOptions>(
    builder.Configuration.GetSection(NotificationWorkerOptions.SectionName));
builder.Services.AddDbContext<TravelCompanionDbContext>(options =>
{
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("TravelCompanionDb"),
        npgsqlOptions => npgsqlOptions.EnableRetryOnFailure());
});
builder.Services.AddScoped<TravelNotificationScheduler>();
builder.Services.AddSingleton<INotificationSender, LoggingNotificationSender>();
builder.Services.AddHostedService<NotificationWorker>();

var host = builder.Build();
host.Run();
