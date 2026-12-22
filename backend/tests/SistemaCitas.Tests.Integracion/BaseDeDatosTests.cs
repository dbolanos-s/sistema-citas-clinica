using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SistemaCitas.Api.Datos;
using SistemaCitas.Api.Dominio;

namespace SistemaCitas.Tests.Integracion;

/// <summary>Las migraciones, sobre bases nuevas y vacías.</summary>
[Collection(ColeccionSql.Nombre)]
public class MigracionesTests(ServidorSql servidor)
{
    private ClinicaDbContext NuevaBase(string nombre) =>
        new(new DbContextOptionsBuilder<ClinicaDbContext>().UseSqlServer(servidor.ConexionA(nombre)).Options);

    [Fact]
    public async Task CreanLaBaseDesdeCeroConLosTresRoles()
    {
        await using var db = NuevaBase("MigracionDesdeCero");
        await db.Database.MigrateAsync();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(["Administrador", "Medico", "Recepcion"], await db.Roles.Select(r => r.Nombre).OrderBy(n => n).ToListAsync());
    }

    /// <summary>Falla si alguien cambia las entidades y olvida "dotnet ef migrations add".</summary>
    [Fact]
    public void EstanAlDiaConElModelo()
    {
        using var db = NuevaBase("SinUsar");
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task SePuedenRevertirYVolverAAplicar()
    {
        await using var db = NuevaBase("MigracionReversible");
        await db.Database.MigrateAsync();
        await db.GetService<IMigrator>().MigrateAsync(Migration.InitialDatabase);
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync());

        await db.Database.MigrateAsync();
        Assert.Equal(3, await db.Roles.CountAsync());
    }

    [Fact]
    public async Task EnDesarrollo_ElArranqueMigraYCargaLosDatosFicticiosUnaSolaVez()
    {
        var conexion = servidor.ConexionA("ArranqueEnDesarrollo");
        for (var arranque = 1; arranque <= 2; arranque++)
        {
            await using var api = new ApiDePrueba(conexion, "Development", ("Seed:ContrasenaDemo", "clave-de-prueba"));
            using var cliente = api.CreateClient(); // Aquí arranca la aplicación.

            Assert.Equal((5, 8, 12), await api.ConBaseAsync(async db =>
                (await db.Usuarios.CountAsync(), await db.Pacientes.CountAsync(), await db.Citas.CountAsync())));
            Assert.True((await cliente.GetAsync("/swagger/v1/swagger.json")).IsSuccessStatusCode);
        }
    }
}

/// <summary>
/// La última barrera: SQL Server rechaza datos inválidos aunque el código se equivoque.
/// Estas pruebas escriben directamente en la base, sin pasar por los servicios.
/// </summary>
public class RestriccionesTests(ServidorSql servidor) : PruebaDeApi(servidor)
{
    private const int Duplicado = 2601, CheckOClaveForanea = 547;

    private async Task RechazaAsync(int numero, string restriccion, Func<Task> escribir)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(escribir);
        var sql = Assert.IsType<SqlException>(error.InnerException);
        Assert.Equal(numero, sql.Number);
        Assert.Contains(restriccion, sql.Message);
    }

    [Fact]
    public async Task UnaCedulaNoSeRepite()
    {
        var existente = await CrearPacienteAsync();
        await RechazaAsync(Duplicado, "IX_Pacientes_Cedula", () => GuardarAsync(new Paciente
        {
            Cedula = existente.Cedula, Nombres = "Otro", Apellidos = "Otro", Telefono = "0000000000"
        }));
    }

    [Fact]
    public async Task UnCorreoNoSeRepiteAunqueCambienLasMayusculas()
    {
        var existente = await GuardarAsync(NuevoUsuario(3));
        var otro = NuevoUsuario(3);
        otro.Correo = existente.Correo.ToUpperInvariant();
        await RechazaAsync(Duplicado, "IX_Usuarios_Correo", () => GuardarAsync(otro));
    }

    [Fact]
    public async Task UnaCitaDebeTerminarDespuesDeEmpezar()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        await RechazaAsync(CheckOClaveForanea, "CK_Citas_Rango", () => GuardarAsync(new Cita
        {
            MedicoId = medico.Id, PacienteId = paciente.Id, Inicio = Lunes(9), Fin = Lunes(9), Motivo = "x", CreadaPorId = medico.UsuarioId
        }));
    }

    [Fact]
    public async Task UnHorarioDebeTerminarDespuesDeEmpezar()
    {
        var medico = await CrearMedicoAsync();
        await RechazaAsync(CheckOClaveForanea, "CK_HorariosAtencion_Rango", () => GuardarAsync(new HorarioAtencion
        {
            MedicoId = medico.Id, Dia = DayOfWeek.Friday, HoraInicio = new(12, 0), HoraFin = new(8, 0)
        }));
    }

    [Fact]
    public async Task DosCitasVigentesNoEmpiezanALaVezPeroUnaCanceladaNoCuenta()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        await CrearCitaAsync(medico, paciente, Lunes(9), EstadoCita.Cancelada);
        await CrearCitaAsync(medico, paciente, Lunes(9), EstadoCita.Cancelada);
        await CrearCitaAsync(medico, paciente, Lunes(9));

        await RechazaAsync(Duplicado, ClinicaDbContext.IndiceInicioUnico, () => CrearCitaAsync(medico, paciente, Lunes(9)));
    }

    [Fact]
    public async Task UnaCitaSoloTieneUnaEntradaDeHistorial()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        var cita = await CrearCitaAsync(medico, paciente, Lunes(9));
        EntradaHistorial Entrada() => new() { PacienteId = paciente.Id, MedicoId = medico.Id, CitaId = cita.Id, Diagnostico = "x", Tratamiento = "x" };

        await GuardarAsync(Entrada());
        await RechazaAsync(Duplicado, "IX_EntradasHistorial_CitaId", () => GuardarAsync(Entrada()));
    }

    [Fact]
    public async Task UnPacienteConCitasNoSePuedeBorrar()
    {
        var (medico, paciente) = (await CrearMedicoAsync(), await CrearPacienteAsync());
        await CrearCitaAsync(medico, paciente, Lunes(9));

        await RechazaAsync(CheckOClaveForanea, "FK_Citas_Pacientes_PacienteId", () => Api.ConBaseAsync(db =>
        {
            db.Remove(db.Pacientes.Single(p => p.Id == paciente.Id));
            return db.SaveChangesAsync();
        }));
    }
}
