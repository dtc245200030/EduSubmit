using NotificationService.Hubs;
using NotificationService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddHostedService<GradingCompletedConsumer>();

// Bật CORS hỗ trợ SignalR (WebSockets / Long Polling) từ giao diện wwwroot của Server
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.SetIsOriginAllowed(_ => true)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

var app = builder.Build();

app.UseCors();

app.MapGet("/", () => "EduSubmit NotificationService is running.");
app.MapHub<NotificationHub>("/hubs/notifications");

app.Run();
