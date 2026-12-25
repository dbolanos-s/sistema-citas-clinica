using Microsoft.EntityFrameworkCore;
using SistemaCitas.Api.Dominio;
using NombresRol = SistemaCitas.Api.Dominio.Roles;

namespace SistemaCitas.Api.Datos;

/// <summary>
/// Describe las tablas. Equivale a models.py en Django: a partir de esta clase,
/// "dotnet ef migrations add" genera las migraciones.
/// </summary>
public class ClinicaDbContext(DbContextOptions<ClinicaDbContext> opciones) : DbContext(opciones)
{
    public const string IndiceInicioUnico = "UX_Citas_MedicoId_Inicio_Vigentes";

    public DbSet<Rol> Roles => Set<Rol>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Medico> Medicos => Set<Medico>();
    public DbSet<HorarioAtencion> HorariosAtencion => Set<HorarioAtencion>();
    public DbSet<Paciente> Pacientes => Set<Paciente>();
    public DbSet<Cita> Citas => Set<Cita>();
    public DbSet<EntradaHistorial> EntradasHistorial => Set<EntradaHistorial>();

    protected override void OnModelCreating(ModelBuilder modelo)
    {
        modelo.Entity<Rol>(e =>
        {
            e.Property(r => r.Nombre).HasMaxLength(30);
            e.HasIndex(r => r.Nombre).IsUnique();
            // Los roles son parte del sistema, no datos de demostración: van en la migración.
            e.HasData(
                new Rol { Id = 1, Nombre = NombresRol.Administrador },
                new Rol { Id = 2, Nombre = NombresRol.Medico },
                new Rol { Id = 3, Nombre = NombresRol.Recepcion });
        });

        modelo.Entity<Usuario>(e =>
        {
            e.Property(u => u.NombreCompleto).HasMaxLength(150);
            e.Property(u => u.Correo).HasMaxLength(200);
            e.Property(u => u.HashContrasena).HasMaxLength(200);
            e.HasIndex(u => u.Correo).IsUnique();
            e.HasOne(u => u.Rol).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        modelo.Entity<Medico>(e =>
        {
            e.Property(m => m.Especialidad).HasMaxLength(100);
            e.Property(m => m.RegistroProfesional).HasMaxLength(30);
            e.HasIndex(m => m.RegistroProfesional).IsUnique();
            e.HasOne(m => m.Usuario).WithOne(u => u.Medico)
                .HasForeignKey<Medico>(m => m.UsuarioId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(m => m.Horarios).WithOne().HasForeignKey(h => h.MedicoId);
        });

        modelo.Entity<HorarioAtencion>(e =>
            e.ToTable("HorariosAtencion", t =>
                t.HasCheckConstraint("CK_HorariosAtencion_Rango", "[HoraFin] > [HoraInicio]")));

        modelo.Entity<Paciente>(e =>
        {
            e.Property(p => p.Cedula).HasMaxLength(10);
            e.Property(p => p.Nombres).HasMaxLength(100);
            e.Property(p => p.Apellidos).HasMaxLength(100);
            e.Property(p => p.Telefono).HasMaxLength(20);
            e.Property(p => p.Correo).HasMaxLength(200);
            e.Property(p => p.Version).IsRowVersion();
            e.HasIndex(p => p.Cedula).IsUnique();
            e.HasIndex(p => new { p.Apellidos, p.Nombres });
        });

        modelo.Entity<Cita>(e =>
        {
            e.ToTable("Citas", t => t.HasCheckConstraint("CK_Citas_Rango", "[Fin] > [Inicio]"));
            e.Property(c => c.Motivo).HasMaxLength(300);
            e.Property(c => c.MotivoCancelacion).HasMaxLength(300);
            e.HasOne(c => c.Medico).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.Paciente).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(c => c.CreadaPor).WithMany().OnDelete(DeleteBehavior.Restrict);

            // Segunda barrera: aunque fallara el bloqueo del servicio, la base rechaza
            // dos citas vigentes del mismo médico con el mismo inicio. (3 = Cancelada)
            e.HasIndex(c => new { c.MedicoId, c.Inicio })
                .IsUnique().HasFilter("[Estado] <> 3").HasDatabaseName(IndiceInicioUnico);
        });

        modelo.Entity<EntradaHistorial>(e =>
        {
            e.Property(h => h.Diagnostico).HasMaxLength(500);
            e.Property(h => h.Tratamiento).HasMaxLength(1000);
            e.Property(h => h.Notas).HasMaxLength(2000);
            e.HasOne(h => h.Paciente).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(h => h.Medico).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(h => h.Cita).WithOne()
                .HasForeignKey<EntradaHistorial>(h => h.CitaId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
