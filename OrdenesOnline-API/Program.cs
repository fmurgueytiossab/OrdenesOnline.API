using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OrdenesOnline.Application.Services;
using OrdenesOnline.Domain.interfaces;
using OrdenesOnline.Infrastructure.Persistence;
using OrdenesOnline.Infrastructure.Repositories;
using OrdenesOnline_API.Features.Propuestas;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.Data.SqlClient;
using OrdenesOnline.Domain.DTO;
using OrdenesOnline_API.Features.Authentication;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("market-hours.json", optional: false, reloadOnChange: true)
    .AddEnvironmentVariables();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddScoped<MarketHoursService>();

var defaultConnection = GetRequiredConnectionString(builder.Configuration, "DefaultConnection");
var opersabConnection = GetRequiredConnectionString(builder.Configuration, "Opersab");
var jwtKey = GetRequiredSetting(builder.Configuration, "Jwt:Key");
var jwtIssuer = GetRequiredSetting(builder.Configuration, "Jwt:Issuer");
var jwtAudience = GetRequiredSetting(builder.Configuration, "Jwt:Audience");

if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException("Jwt:Key debe tener al menos 32 bytes.");
}

builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(defaultConnection));
builder.Services.AddDbContext<OpersabDbContext>(options => options.UseSqlServer(opersabConnection));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ClockSkew = TimeSpan.Zero
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var email = context.Principal?.FindFirst(JwtRegisteredClaimNames.Email)?.Value;
                if (email is null || !int.TryParse(context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id))
                {
                    context.Fail("Identidad autenticada inválida.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                if (!await db.Representantes.AsNoTracking().AnyAsync(user => user.RepresentanteId == id
                    && user.Activo && user.CorreoCorporativo == email, context.HttpContext.RequestAborted))
                    context.Fail("La cuenta ya no está activa o su correo ha cambiado.");
            }
        };
    });

builder.Services.AddAuthorization(options=>options.AddPolicy("AdministrarRepresentantes",policy=>
    policy.RequireAuthenticatedUser().AddRequirements(new RepresentantesAdminRequirement())));
builder.Services.AddScoped<IAuthorizationHandler,RepresentantesAdminHandler>();
builder.Services.AddScoped<IRepresentantesConfiguracionRepository,RepresentantesConfiguracionRepository>();
builder.Services.AddScoped<IOpersabRepresentantesRepository,OpersabRepresentantesRepository>();
builder.Services.AddScoped<RepresentantesConfiguracionService>();
builder.Services.AddScoped<RepresentanteAusenciasService>();
builder.Services.AddScoped<GruposRepresentantesService>();
builder.Services.AddScoped<ReglasResponsablesAdministracionService>();
builder.Services.AddScoped<IPropuestaResponsablesService>(sp=>sp.GetRequiredService<RepresentantesConfiguracionService>());

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy
            .WithOrigins(
                "http://localhost:4200",
                "https://ordenes.seminariosab.com.pe",
                "https://ordenestest.seminariosab.com.pe",
                "https://ordenesclitst.seminariosab.com.pe"
                )
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/problem+json";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Se excedió el límite de solicitudes.",
                Detail = "Espere unos minutos antes de volver a intentarlo."
            },
            cancellationToken);
    };

    options.AddPolicy("login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetClientPartition(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.AddPolicy("password-recovery", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetClientPartition(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(15),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.AddPolicy("proposal-review", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            GetClientPartition(context),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

builder.Services.AddScoped<IPropuestaRepository, PropuestaRepository>();
builder.Services.AddScoped<IPropuestaSolicitudRepository, PropuestaSolicitudRepository>();
builder.Services.AddScoped<PropuestaService>();
builder.Services.AddScoped<PropuestaClienteService>();
builder.Services.AddSingleton<DocuSignOptions>();
builder.Services.AddHttpClient("DocuSign", client => client.Timeout = TimeSpan.FromSeconds(45));
builder.Services.AddSingleton(sp => new DocuSignClient(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("DocuSign"), sp.GetRequiredService<DocuSignOptions>()));
builder.Services.AddScoped<IClienteFirmantesRepository, ClienteFirmantesRepository>();
builder.Services.AddScoped<IPropuestaDocuSignRepository, PropuestaDocuSignRepository>();
builder.Services.AddScoped<IDocuSignPropuestas, DocuSignPropuestasService>();
builder.Services.AddScoped<DocuSignDocumentoService>();
builder.Services.AddScoped<IPropuestaSeguimientoRepository, PropuestaSeguimientoRepository>();
builder.Services.AddScoped<PropuestaSeguimientoService>();
builder.Services.AddScoped<PropuestaCancelacionService>();
builder.Services.AddScoped<IActionTokenRepository, ActionTokenRepository>();
builder.Services.AddScoped<ActionTokenService>();

builder.Services.AddScoped<IRepresentanteRepository, RepresentanteRepository>();
builder.Services.AddScoped<RepresentanteService>();
builder.Services.AddScoped<IRepresentanteClientScopeRepository, RepresentanteClientScopeRepository>();

builder.Services.AddScoped<IValorRepository, ValorRepository>();
builder.Services.AddScoped<ValorService>();

builder.Services.AddScoped<IClienteRepository, ClienteRepository>();
builder.Services.AddScoped<ClienteService>();

builder.Services.AddHttpClient<ZapierService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
});
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<PasswordRecoveryService>();

builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseExceptionHandler();
app.Use(async (context,next)=>
{
    try { await next(context); }
    catch(RepresentantesBusinessException ex)
    {
        context.Response.StatusCode=ex.StatusCode;
        await context.Response.WriteAsJsonAsync(new ProblemDetails{Status=ex.StatusCode,Title=ex.Message});
    }
    catch(DbUpdateConcurrencyException)
    {
        context.Response.StatusCode=409;
        await context.Response.WriteAsJsonAsync(new ProblemDetails{Status=409,Title="El registro cambio. Actualice y vuelva a seleccionar."});
    }
    catch(SqlException ex) when(ex.Number is 1205 or 51103)
    {
        context.Response.StatusCode=409;
        await context.Response.WriteAsJsonAsync(new ProblemDetails{Status=409,Title="La configuracion cambio o esta siendo modificada. Actualice y reintente."});
    }
});
app.UseStatusCodePages();
app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseCors("AllowFrontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (!app.Environment.IsProduction())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapControllers();
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();

static string GetRequiredSetting(IConfiguration configuration, string key)
{
    var value = configuration[key];
    return !string.IsNullOrWhiteSpace(value)
        ? value
        : throw new InvalidOperationException($"Falta la configuración obligatoria '{key}'.");
}

static string GetRequiredConnectionString(IConfiguration configuration, string name)
{
    var value = configuration.GetConnectionString(name);
    return !string.IsNullOrWhiteSpace(value)
        ? value
        : throw new InvalidOperationException($"Falta la cadena de conexión '{name}'.");
}

static string GetClientPartition(HttpContext context) =>
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown-client";

public partial class Program;
