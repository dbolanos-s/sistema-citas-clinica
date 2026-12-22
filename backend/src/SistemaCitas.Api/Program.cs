using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using SistemaCitas.Api.Controllers;
using SistemaCitas.Api.Datos;
using SistemaCitas.Api.Dominio;
using SistemaCitas.Api.Infraestructura;
using SistemaCitas.Api.Repositorios;
using SistemaCitas.Api.Servicios;

// Este archivo cumple el papel de settings.py en Django: registra las piezas y arma la aplicación.
var builder = WebApplication.CreateBuilder(args);
var servicios = builder.Services;

// ---------- Configuración (se valida al arrancar, no en la primera solicitud) ----------
servicios.AddOptions<OpcionesJwt>().BindConfiguration("Jwt").ValidateDataAnnotations().ValidateOnStart();
servicios.AddOptions<OpcionesSeguridad>().BindConfiguration("Seguridad").ValidateDataAnnotations().ValidateOnStart();
servicios.AddOptions<OpcionesClinica>().BindConfiguration("Clinica").ValidateDataAnnotations().ValidateOnStart();

// ---------- Base de datos ----------
servicios.AddDbContext<ClinicaDbContext>(o => o.UseSqlServer(
    builder.Configuration.GetConnectionString("SistemaCitas")
    ?? throw new InvalidOperationException(
        "Falta ConnectionStrings:SistemaCitas. Ejecuta scripts/preparar-entorno.ps1.")));

// ---------- Capas: "cuando alguien pida la interfaz, entrega esta clase" ----------
// Scoped = una instancia por solicitud HTTP; todas comparten el mismo DbContext.
servicios.AddScoped<IUnidadDeTrabajo, UnidadDeTrabajo>();
servicios.AddScoped<IUsuarioRepository, UsuarioRepository>();
servicios.AddScoped<IPacienteRepository, PacienteRepository>();
servicios.AddScoped<IMedicoRepository, MedicoRepository>();
servicios.AddScoped<ICitaRepository, CitaRepository>();
servicios.AddScoped<IHistorialRepository, HistorialRepository>();

servicios.AddScoped<IAuthService, AuthService>();
servicios.AddScoped<IPacienteService, PacienteService>();
servicios.AddScoped<IMedicoService, MedicoService>();
servicios.AddScoped<ICitaService, CitaService>();
servicios.AddScoped<IHistorialService, HistorialService>();
servicios.AddScoped<AccesoPacientes>();

servicios.AddHttpContextAccessor();
servicios.AddScoped<IUsuarioActual, UsuarioActual>();
servicios.AddSingleton<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
servicios.AddSingleton(TimeProvider.System); // Reloj inyectable: las pruebas fijan su propia hora.

// ---------- Autenticación y autorización ----------
servicios.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
servicios.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<OpcionesJwt>>((o, jwt) =>
    {
        o.MapInboundClaims = false; // Conserva los nombres "sub" y "role" tal como se emiten.
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Value.Emisor,
            ValidAudience = jwt.Value.Audiencia,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Value.Clave)),
            ValidateIssuerSigningKey = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = ClaimsJwt.Nombre,
            RoleClaimType = ClaimsJwt.Rol
        };
        o.Events = new JwtBearerEvents
        {
            // Un JWT sigue siendo válido hasta que vence. Esta consulta permite que
            // desactivar a un usuario tenga efecto inmediato, a cambio de una lectura por solicitud.
            OnTokenValidated = async contexto =>
            {
                var db = contexto.HttpContext.RequestServices.GetRequiredService<ClinicaDbContext>();
                var activo = int.TryParse(contexto.Principal?.FindFirst(ClaimsJwt.Id)?.Value, out var id)
                    && await db.Usuarios.AnyAsync(u => u.Id == id && u.Activo, contexto.HttpContext.RequestAborted);
                if (!activo)
                {
                    contexto.Fail("El usuario no existe o está inactivo.");
                }
            }
        };
    });

// Seguro por defecto: todo endpoint exige sesión, salvo que diga [AllowAnonymous].
servicios.AddAuthorizationBuilder().SetFallbackPolicy(
    new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Frena los intentos de adivinar contraseñas: 10 por minuto y por dirección IP, salvo que se configure otro valor.
servicios.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthController.LimiteLogin, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = http.RequestServices.GetRequiredService<IOptions<OpcionesSeguridad>>().Value.IntentosLoginPorMinuto,
            Window = TimeSpan.FromMinutes(1)
        }));
});

// ---------- HTTP, errores y documentación ----------
servicios.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
servicios.AddProblemDetails();
servicios.AddExceptionHandler<ManejadorExcepciones>();

servicios.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Sistema de citas y gestión clínica",
        Version = "v1",
        Description = "Usa POST /api/auth/login, copia el token y pégalo en Authorize. Todos los datos son ficticios."
    });
    o.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml"));
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Pega solo el token, sin la palabra Bearer."
    });
    o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", doc)] = []
    });
});

var app = builder.Build();

// ---------- Orden de los middleware: cada solicitud los atraviesa de arriba abajo ----------
app.UseExceptionHandler();
app.UseStatusCodePages(); // Da formato ProblemDetails también a 401, 403, 404 y 429.

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(o => o.DocumentTitle = "API · Sistema de citas");
}

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication(); // ¿Quién eres?    (falla → 401)
app.UseAuthorization();  // ¿Tienes permiso? (falla → 403)
app.MapControllers();

// Solo en desarrollo: crea o actualiza la base y carga los datos ficticios.
if (app.Environment.IsDevelopment())
{
    await using var alcance = app.Services.CreateAsyncScope();
    var db = alcance.ServiceProvider.GetRequiredService<ClinicaDbContext>();
    await db.Database.MigrateAsync();

    if (app.Configuration["Seed:ContrasenaDemo"] is { Length: > 0 } contrasena)
    {
        await DatosDemo.CargarAsync(
            db,
            alcance.ServiceProvider.GetRequiredService<IPasswordHasher<Usuario>>(),
            contrasena,
            alcance.ServiceProvider.GetRequiredService<IOptions<OpcionesClinica>>().Value.Zona,
            DateTimeOffset.UtcNow);
    }
}

app.Run();
