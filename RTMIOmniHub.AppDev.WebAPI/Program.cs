using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using RTMIOmniHub.AppDev.WebAPI.Services;
using Mapster;
using MapsterMapper;
using RTMIOmniHub.AppDev.WebAPI.Mapping;
using RTMIOmniHub.AppDev.WebAPI.Repositories;
using RTMIOmniHub.AppDev.WebAPI.Repositories.Interfaces;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// SwaggerGen + JWT Bearer configuration
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "RTMIOmniHub.AppDev.WebAPI",
        Version = "v1",
        Description = "Bus reservation and terminal operations API"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter your JWT token (without the 'Bearer ' prefix)."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
    });
});

// Allow React dev/prod origins
builder.Services.AddCors(options =>
{
    options.AddPolicy("ReactCors", policy =>
    {
        policy.WithOrigins(
                "http://localhost:3000",
                "http://localhost:5173",
                "http://127.0.0.1:5173",
                "http://127.0.0.1:3000"
            )
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// Application services
builder.Services.AddSingleton<PasswordHasherService>();
builder.Services.AddSingleton<JwtTokenService>();

// JWT Authentication (same defaults as JwtTokenService)
var jwtKey = builder.Configuration["Jwt:Key"] ?? "FallbackSecretKeyMustBeAtLeast32Chars!!";
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "RTMIOmniHub.AppDev.WebAPI";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "RTMIOmniHub.ReactClient";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.Name
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddSwaggerGen(c =>
{
    // ...keep anything you already have here...

    c.CustomSchemaIds(t => t.FullName);                  // two classes with the same short name
    c.ResolveConflictingActions(apis => apis.First());   // two actions with the same route
});
// Mapster (maps database rows to API objects)
var mapsterConfig = TypeAdapterConfig.GlobalSettings;
MappingConfig.Register(mapsterConfig);
builder.Services.AddSingleton(mapsterConfig);
builder.Services.AddScoped<IMapper, ServiceMapper>();

// Repositories
builder.Services.AddScoped<ITripRepository, TripRepository>();
var app = builder.Build();

// Swagger + Swagger UI middleware
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "RTMIOmniHub.AppDev.WebAPI v1");
        options.RoutePrefix = "swagger";
    });
}

app.UseCors("ReactCors");

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new
{
    service = "RTMIOmniHub.AppDev.WebAPI",
    status = "Running",
    endpoints = new[]
    {
        "/api/auth/login",
        "/api/auth/register-passenger",
        "/api/auth/register-employee",
        "/api/passenger/routes",
        "/api/dispatcher/trips",
        "/api/ticketing/bookings",
        "/api/superadmin/routes"
    }
}));

app.MapControllers();

app.Run();