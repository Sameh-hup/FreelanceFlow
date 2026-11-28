using App.BLL.Extensions;
using App.DAL.Data;
using App.Mvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.AI;
using System.ClientModel;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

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
        await DbInitializer.SeedAsync(services);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred during database migration/seeding.");
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
