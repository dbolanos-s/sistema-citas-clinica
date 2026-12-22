namespace SistemaCitas.Api.Dominio;

/// <summary>
/// Reglas puras de las citas: no consultan la base de datos ni el reloj,
/// reciben todo como parámetro. Por eso son fáciles de probar.
/// </summary>
public static class ReglasCita
{
    public const int DuracionMinima = 15;
    public const int DuracionMaxima = 120;
    public const int Intervalo = 15;

    /// <summary>Límite técnico: sin él, sumar minutos al 31-12-9999 desborda la fecha y la API responde 500.</summary>
    public const int AnioMaximo = 2100;

    public static void ValidarAnio(int anio)
    {
        if (anio > AnioMaximo)
        {
            throw new ReglaNegocioException($"La fecha no puede ser posterior al año {AnioMaximo}.");
        }
    }

    public static void ValidarDuracion(int minutos)
    {
        if (minutos < DuracionMinima || minutos > DuracionMaxima || minutos % Intervalo != 0)
        {
            throw new ReglaNegocioException(
                $"La cita debe durar entre {DuracionMinima} y {DuracionMaxima} minutos, en múltiplos de {Intervalo}.");
        }
    }

    public static void ValidarQueNoEsteEnElPasado(DateTimeOffset inicio, DateTimeOffset ahora)
    {
        if (inicio <= ahora)
        {
            throw new ReglaNegocioException("La cita no puede empezar en el pasado.");
        }
    }

    /// <summary>La cita debe caber completa en un mismo bloque de atención.</summary>
    public static void ValidarDentroDelHorario(
        DateTimeOffset inicio, DateTimeOffset fin, IEnumerable<HorarioAtencion> horarios, TimeZoneInfo zona)
    {
        if (!CabeEnHorario(inicio, fin, horarios, zona))
        {
            throw new ReglaNegocioException("La cita está fuera del horario de atención del médico.");
        }
    }

    public static bool CabeEnHorario(
        DateTimeOffset inicio, DateTimeOffset fin, IEnumerable<HorarioAtencion> horarios, TimeZoneInfo zona)
    {
        // Las citas viajan en UTC y los horarios son hora local: se compara en hora local.
        var inicioLocal = TimeZoneInfo.ConvertTime(inicio, zona);
        var finLocal = TimeZoneInfo.ConvertTime(fin, zona);

        return inicioLocal.Date == finLocal.Date && horarios.Any(h =>
            h.Dia == inicioLocal.DayOfWeek &&
            h.HoraInicio <= TimeOnly.FromTimeSpan(inicioLocal.TimeOfDay) &&
            h.HoraFin >= TimeOnly.FromTimeSpan(finLocal.TimeOfDay));
    }

    /// <summary>
    /// Dos intervalos se solapan si cada uno empieza antes de que termine el otro.
    /// Con "menor que" estricto, una cita puede empezar justo cuando acaba la anterior.
    /// </summary>
    public static bool SeSolapan(DateTimeOffset inicioA, DateTimeOffset finA, DateTimeOffset inicioB, DateTimeOffset finB)
        => inicioA < finB && inicioB < finA;

    public static void ValidarQueSePuedeModificar(Cita cita, DateTimeOffset ahora)
    {
        if (cita.Estado != EstadoCita.Programada)
        {
            throw new ConflictoException($"La cita ya está {cita.Estado.ToString().ToLowerInvariant()} y no se puede modificar.");
        }

        if (cita.Inicio <= ahora)
        {
            throw new ConflictoException("La cita ya empezó y no se puede modificar.");
        }
    }

    public static void ValidarBloques(IReadOnlyCollection<HorarioAtencion> bloques)
    {
        if (bloques.Any(b => b.HoraFin <= b.HoraInicio))
        {
            throw new ReglaNegocioException("En cada bloque, la hora de fin debe ser posterior a la de inicio.");
        }

        // Las citas empiezan en múltiplos de 15 minutos: un bloque desde las 8:10 ofrecería
        // horas (8:10, 8:25…) que después no se podrían reservar.
        var intervalo = TimeSpan.FromMinutes(Intervalo).Ticks;
        if (bloques.Any(b => b.HoraInicio.Ticks % intervalo != 0 || b.HoraFin.Ticks % intervalo != 0))
        {
            throw new ReglaNegocioException($"Los bloques deben empezar y terminar en múltiplos de {Intervalo} minutos.");
        }

        foreach (var dia in bloques.GroupBy(b => b.Dia))
        {
            var ordenados = dia.OrderBy(b => b.HoraInicio).ToList();
            for (var i = 1; i < ordenados.Count; i++)
            {
                if (ordenados[i].HoraInicio < ordenados[i - 1].HoraFin)
                {
                    throw new ReglaNegocioException("Hay bloques de atención solapados en un mismo día.");
                }
            }
        }
    }
}
