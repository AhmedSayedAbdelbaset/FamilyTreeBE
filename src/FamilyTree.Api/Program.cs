using System.Text.Json.Serialization;
using FamilyTree.Api.Access;
using FamilyTree.Api.Infrastructure;
using FamilyTree.Application;
using FamilyTree.Application.Access;
using FamilyTree.Infrastructure;
using FamilyTree.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

const string FrontendCorsPolicy = "Frontend";

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApplication()
    .AddInfrastructure(builder.Configuration);

// Access tokens are signed with Data Protection keys. Keeping the keys on disk means
// people don't have to enter their code again after every app restart.
var keysPath = builder.Configuration["DataProtection:KeysPath"]
               ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys");
builder.Services.AddDataProtection()
    .SetApplicationName("FamilyTree")
    .PersistKeysToFileSystem(Directory.CreateDirectory(keysPath));

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<AccessTokens>();
builder.Services.AddScoped<ICurrentAccess, HttpCurrentAccess>();
builder.Services.AddAppRateLimits(builder.Configuration);

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AppExceptionHandler>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddCors(options =>
{
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    options.AddPolicy(FrontendCorsPolicy, policy =>
        policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Local development always migrates; hosted environments opt in with Database:MigrateOnStartup.
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<FamilyTreeDbContext>().Database.MigrateAsync();
}

app.UseHttpsRedirection();
app.UseCors(FrontendCorsPolicy);
app.UseRateLimiter();

// In the hosted single-site setup the Angular build lives in wwwroot.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthorization();
app.MapControllers();

// Angular routes such as /families/{id} are served index.html. "nonfile" leaves real files
// (main-*.js, favicon.ico) to the static file middleware; unknown /api paths stay 404.
app.MapFallbackToFile("{*path:nonfile:regex(^(?!api/).*$)}", "index.html");

app.Run();
