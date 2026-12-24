using Microsoft.EntityFrameworkCore;
using Worker;
using Worker.Data;

var builder = Host.CreateApplicationBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Missing DefaultConnection in appsettings.json");

builder.Services.AddDbContext<WorkerDbContext>(options =>
    options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString)));

builder.Services.AddHostedService<GradingWorker>();

var host = builder.Build();
await host.RunAsync();
