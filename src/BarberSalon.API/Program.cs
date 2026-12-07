using BarberSalon.API;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddApiServices(builder.Configuration);

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Beauty Salon API v1");
    c.RoutePrefix = "swagger";
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost
});

var webRootPath = app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot");
try
{
    Directory.CreateDirectory(webRootPath);
    app.Environment.WebRootPath = webRootPath;
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(webRootPath),
        RequestPath = string.Empty
    });
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "Could not initialize wwwroot directory at {WebRootPath}; static file serving skipped.", webRootPath);
}

app.UseCors(BarberSalon.API.DependencyInjection.CorsPolicyName);

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Redirect("/swagger"));
app.MapControllers();

// Initialize database schema on startup without seeding demo/test data (skip during integration testing)
if (!app.Environment.IsEnvironment("Testing"))
{
    try
    {
        await BarberSalon.Infrastructure.Persistence.DbSeeder.InitializeSchemaAsync(app.Services);
    }
    catch (Exception ex)
    {
        var logger = app.Services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "Database connection or schema initialization failed on startup. Verify PostgreSQL is running and ConnectionStrings:DefaultConnection is correct. Error: {Message}", ex.Message);
        Console.Error.WriteLine($"[STARTUP DATABASE ERROR] Database connection or schema initialization failed: {ex.Message}");
    }
}

app.Run();

/// <summary>Host entry point, exposed as public so it can be used by WebApplicationFactory integration tests.</summary>
public partial class Program { }
