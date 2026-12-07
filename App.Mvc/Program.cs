using App.BLL.Extensions;
using App.DAL.Data;
using App.Mvc.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.AI;
using System.ClientModel;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// Honor X-Forwarded-For / X-Forwarded-Proto when the app runs behind a proxy or load balancer.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
});

// AI chat: at most 20 requests per minute per signed-in user.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("ai-chat", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.Identity?.Name ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.Identity?.Name ?? httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection"));
    options.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
});

// Add Identity Services 
builder.Services.AddIdentityServices();

// Add BLL Services
builder.Services.AddBllServices();

// AI chat
builder.Services.AddChatClient(sp =>
{
    var config = builder.Configuration;

    IChatClient chatClient = new OpenAI.Chat.ChatClient(
        config["Ai:Model"],
        new ApiKeyCredential(config["Ai:ApiKey"]!),
        new OpenAI.OpenAIClientOptions()
        {
            Endpoint = new Uri(config["Ai:BaseUri"]!)
        })
      .AsIChatClient()
      .AsBuilder()
      .UseFunctionInvocation(configure : inv =>
      {
          inv.AllowConcurrentInvocation = false;
      })
      .Build();
    return chatClient;
});

var app = builder.Build();

// Seed initial Roles, Admin user and Demo data on startup
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var seedLogger = services.GetRequiredService<ILogger<Program>>();
        var config = services.GetRequiredService<IConfiguration>();
        _ = bool.TryParse(config["Seed:Demo"], out var seedDemoFlag);
        var seedOptions = new SeedOptions
        {
            AdminEmail = config["Seed:AdminEmail"],
            AdminPassword = config["Seed:AdminPassword"],
            DemoPassword = config["Seed:DemoPassword"],
            SeedDemo = app.Environment.IsDevelopment() || seedDemoFlag,
            Warn = message => seedLogger.LogWarning("{SeedMessage}", message)
        };
        await DbInitializer.SeedAsync(services, seedOptions);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred during database migration/seeding.");
    }
}

// Configure the HTTP request pipeline.
app.UseForwardedHeaders();
app.UseResponseCompression();

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        // Cache static assets for a day outside Development (in Development they are never cached, so edits show up).
        if (!app.Environment.IsDevelopment())
        {
            ctx.Context.Response.Headers["Cache-Control"] = "public,max-age=86400";
        }
    }
});
app.UseRouting();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
