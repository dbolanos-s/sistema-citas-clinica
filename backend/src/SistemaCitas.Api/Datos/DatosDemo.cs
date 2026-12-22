using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SistemaCitas.Api.Dominio;
using NombresRol = SistemaCitas.Api.Dominio.Roles;

namespace SistemaCitas.Api.Datos;

/// <summary>
/// Datos FICTICIOS para desarrollo. Las cédulas empiezan con 99, que no corresponde a ninguna
/// provincia de Ecuador, y los correos usan el dominio reservado "example.com".
/// </summary>
public static class DatosDemo
{
    public static async Task CargarAsync(
        ClinicaDbContext db, IPasswordHasher<Usuario> hasher, string contrasena, TimeZoneInfo zona, DateTimeOffset ahora)
    {
        if (await db.Usuarios.AnyAsync())
        {
            return; // Ya se cargaron: no se duplican al reiniciar.
        }

        var roles = await db.Roles.ToDictionaryAsync(r => r.Nombre);

        Usuario NuevoUsuario(string nombre, string correo, string rol)
        {
            var u = new Usuario { NombreCompleto = nombre, Correo = correo, Rol = roles[rol] };
            u.HashContrasena = hasher.HashPassword(u, contrasena);
            return u;
        }

        Medico NuevoMedico(string nombre, string correo, string especialidad, string registro, params (int Desde, int Hasta)[] bloques) => new()
        {
            Usuario = NuevoUsuario(nombre, correo, NombresRol.Medico),
            Especialidad = especialidad,
            RegistroProfesional = registro,
            Horarios = Enum.GetValues<DayOfWeek>()
                .Where(d => d is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                .SelectMany(d => bloques.Select(b => new HorarioAtencion
                {
                    Dia = d, HoraInicio = new TimeOnly(b.Desde, 0), HoraFin = new TimeOnly(b.Hasta, 0)
                })).ToList()
        };

        var admin = NuevoUsuario("Adriana Demo", "admin@clinica.example.com", NombresRol.Administrador);
        var recepcion = NuevoUsuario("Rocío Demo", "recepcion@clinica.example.com", NombresRol.Recepcion);
        var vera = NuevoMedico("Dra. Valeria Ficticia", "medico1@clinica.example.com", "Medicina general", "DEMO-001", (8, 12), (14, 17));
        var paz = NuevoMedico("Dr. Pablo Ejemplo", "medico2@clinica.example.com", "Cardiología", "DEMO-002", (9, 13));
        var sol = NuevoMedico("Dra. Sofía Muestra", "medico3@clinica.example.com", "Pediatría", "DEMO-003", (14, 18));
        db.AddRange(admin, recepcion, vera, paz, sol);

        Paciente NuevoPaciente(int n, string nombres, string apellidos, int anio) => new()
        {
            Cedula = $"99000000{n:00}", Nombres = nombres, Apellidos = apellidos,
            FechaNacimiento = new DateOnly(anio, n % 12 + 1, n + 3),
            Telefono = $"00000000{n:00}", Correo = $"paciente{n}@example.com"
        };

        Paciente[] p =
        [
            NuevoPaciente(1, "Ana Lucía", "Inventada Ríos", 1988),
            NuevoPaciente(2, "Bruno", "Prueba Salas", 1975),
            NuevoPaciente(3, "Carla", "Simulada Mora", 1993),
            NuevoPaciente(4, "Diego", "Supuesto León", 1961),
            NuevoPaciente(5, "Elena", "Imaginaria Paz", 2001),
            NuevoPaciente(6, "Fabián", "Maqueta Cruz", 2016),
            NuevoPaciente(7, "Gabriela", "Boceto Luna", 2019),
            NuevoPaciente(8, "Hugo", "Borrador Vega", 1980)
        ];
        db.AddRange(p.Cast<object>());

        // Las fechas se calculan desde hoy para que la agenda nunca aparezca vacía.
        var hoy = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, zona).DateTime);
        DateOnly DiaHabil(int distancia)
        {
            var dia = hoy;
            for (var faltan = Math.Abs(distancia); faltan > 0;)
            {
                dia = dia.AddDays(Math.Sign(distancia));
                if (dia.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) faltan--;
            }
            return dia;
        }

        Cita NuevaCita(Medico m, Paciente pac, int distancia, int hora, int minuto, int duracion, string motivo, EstadoCita estado)
        {
            var inicio = new DateTimeOffset(
                TimeZoneInfo.ConvertTimeToUtc(DiaHabil(distancia).ToDateTime(new TimeOnly(hora, minuto)), zona), TimeSpan.Zero);
            var cita = new Cita
            {
                Medico = m, Paciente = pac, Inicio = inicio, Fin = inicio.AddMinutes(duracion), Motivo = motivo,
                Estado = estado, CreadaPor = recepcion, CreadaEn = ahora.AddDays(-15),
                MotivoCancelacion = estado == EstadoCita.Cancelada ? "El paciente pidió cancelar (dato ficticio)." : null
            };
            db.Add(cita);
            return cita;
        }

        void NuevaEntrada(Cita c, string diagnostico, string tratamiento, string? notas = null) => db.Add(new EntradaHistorial
        {
            Paciente = c.Paciente, Medico = c.Medico, Cita = c, RegistradaEn = c.Fin,
            Diagnostico = diagnostico, Tratamiento = tratamiento, Notas = notas
        });

        // Pasadas y atendidas
        NuevaEntrada(NuevaCita(vera, p[0], -5, 9, 0, 30, "Control anual", EstadoCita.Atendida),
            "Control sin hallazgos (ejemplo)", "Mantener hábitos saludables", "Entrada ficticia de demostración.");
        NuevaEntrada(NuevaCita(vera, p[1], -4, 10, 0, 30, "Dolor de cabeza", EstadoCita.Atendida),
            "Cefalea tensional (ejemplo)", "Reposo e hidratación");
        NuevaEntrada(NuevaCita(paz, p[3], -3, 9, 30, 45, "Chequeo cardiológico", EstadoCita.Atendida),
            "Presión arterial en observación (ejemplo)", "Registro diario de presión por dos semanas");
        NuevaEntrada(NuevaCita(sol, p[5], -2, 15, 0, 30, "Control de crecimiento", EstadoCita.Atendida),
            "Crecimiento acorde a la edad (ejemplo)", "Próximo control en seis meses");
        // Pasada y pendiente de registrar: permite probar "registrar atención".
        NuevaCita(vera, p[2], -1, 11, 0, 30, "Consulta general", EstadoCita.Programada);

        // Próximas
        NuevaCita(vera, p[0], 1, 9, 0, 30, "Seguimiento", EstadoCita.Programada);
        NuevaCita(vera, p[4], 1, 10, 0, 45, "Primera consulta", EstadoCita.Programada);
        NuevaCita(paz, p[3], 1, 11, 0, 30, "Revisión de resultados", EstadoCita.Programada);
        NuevaCita(sol, p[6], 1, 15, 30, 30, "Vacunas", EstadoCita.Programada);
        NuevaCita(vera, p[1], 2, 14, 30, 30, "Control", EstadoCita.Programada);
        NuevaCita(paz, p[7], 2, 9, 0, 60, "Electrocardiograma", EstadoCita.Programada);
        NuevaCita(sol, p[5], 2, 14, 0, 30, "Resfriado", EstadoCita.Cancelada);

        await db.SaveChangesAsync();
    }
}
