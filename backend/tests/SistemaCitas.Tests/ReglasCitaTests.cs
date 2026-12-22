using SistemaCitas.Api.Dominio;

namespace SistemaCitas.Tests;

/// <summary>Reglas puras: sin base de datos ni reloj real.</summary>
public class ReglasCitaTests
{
    private static readonly TimeZoneInfo Guayaquil = TimeZoneInfo.FindSystemTimeZoneById("America/Guayaquil");

    // Lunes 4 de enero de 2027, hora de Guayaquil (UTC-5).
    private static DateTimeOffset Lunes(int hora, int minuto = 0) => new(2027, 1, 4, hora, minuto, 0, TimeSpan.FromHours(-5));

    private static readonly HorarioAtencion[] Horario =
    [
        new() { Dia = DayOfWeek.Monday, HoraInicio = new(8, 0), HoraFin = new(12, 0) },
        new() { Dia = DayOfWeek.Monday, HoraInicio = new(14, 0), HoraFin = new(17, 0) }
    ];

    [Theory]
    [InlineData(9, 0, 9, 30, true)]    // idéntica
    [InlineData(9, 15, 9, 45, true)]   // empieza durante la otra
    [InlineData(8, 45, 9, 15, true)]   // termina durante la otra
    [InlineData(8, 0, 10, 0, true)]    // la contiene
    [InlineData(9, 30, 10, 0, false)]  // empieza justo cuando la otra termina
    [InlineData(8, 30, 9, 0, false)]   // termina justo cuando la otra empieza
    [InlineData(11, 0, 11, 30, false)] // separada
    public void SeSolapan_ComparaCon_9_00_a_9_30(int h1, int m1, int h2, int m2, bool esperado) =>
        Assert.Equal(esperado, ReglasCita.SeSolapan(Lunes(9), Lunes(9, 30), Lunes(h1, m1), Lunes(h2, m2)));

    [Theory]
    [InlineData(8, 0, 8, 30, true)]     // primer espacio del bloque
    [InlineData(11, 30, 12, 0, true)]   // último espacio del bloque
    [InlineData(11, 45, 12, 15, false)] // se pasa del final
    [InlineData(12, 30, 13, 0, false)]  // en el descanso
    [InlineData(7, 45, 8, 15, false)]   // empieza antes de abrir
    public void CabeEnHorario_ExigeUnSoloBloque(int h1, int m1, int h2, int m2, bool esperado) =>
        Assert.Equal(esperado, ReglasCita.CabeEnHorario(Lunes(h1, m1), Lunes(h2, m2), Horario, Guayaquil));

    [Fact]
    public void CabeEnHorario_ConvierteUtcAHoraLocal()
    {
        // 13:00 UTC son las 8:00 en Guayaquil: válida. Las 8:00 UTC serían las 3:00: inválida.
        var ochoLocal = new DateTimeOffset(2027, 1, 4, 13, 0, 0, TimeSpan.Zero);
        var tresLocal = new DateTimeOffset(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

        Assert.True(ReglasCita.CabeEnHorario(ochoLocal, ochoLocal.AddMinutes(30), Horario, Guayaquil));
        Assert.False(ReglasCita.CabeEnHorario(tresLocal, tresLocal.AddMinutes(30), Horario, Guayaquil));
    }

    [Fact]
    public void CabeEnHorario_RechazaUnDiaSinAtencion() =>
        Assert.False(ReglasCita.CabeEnHorario(Lunes(9).AddDays(1), Lunes(9, 30).AddDays(1), Horario, Guayaquil));

    [Fact]
    public void CabeEnHorario_RechazaUnaCitaQueCruzaLaMedianoche()
    {
        HorarioAtencion[] nocturno = [new() { Dia = DayOfWeek.Monday, HoraInicio = new(0, 0), HoraFin = new(23, 45) }];
        Assert.False(ReglasCita.CabeEnHorario(Lunes(23, 30), Lunes(23, 30).AddHours(1), nocturno, Guayaquil));
    }

    [Theory]
    [InlineData(15)]
    [InlineData(120)]
    public void ValidarDuracion_AceptaLosExtremos(int minutos) => ReglasCita.ValidarDuracion(minutos);

    [Theory]
    [InlineData(-15)]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(20)]
    [InlineData(135)]
    public void ValidarDuracion_RechazaValoresNoPermitidos(int minutos) =>
        Assert.Throws<ReglaNegocioException>(() => ReglasCita.ValidarDuracion(minutos));

    [Fact]
    public void ValidarBloques_RechazaBloquesSolapados()
    {
        HorarioAtencion[] bloques =
        [
            new() { Dia = DayOfWeek.Monday, HoraInicio = new(8, 0), HoraFin = new(12, 0) },
            new() { Dia = DayOfWeek.Monday, HoraInicio = new(11, 0), HoraFin = new(13, 0) }
        ];

        Assert.Throws<ReglaNegocioException>(() => ReglasCita.ValidarBloques(bloques));
    }

    [Theory]
    [InlineData(8, 8)]
    [InlineData(12, 8)]
    public void ValidarBloques_RechazaUnFinQueNoEsPosterior(int inicio, int fin) =>
        Assert.Throws<ReglaNegocioException>(() => ReglasCita.ValidarBloques(
            [new HorarioAtencion { Dia = DayOfWeek.Monday, HoraInicio = new(inicio, 0), HoraFin = new(fin, 0) }]));

    [Fact]
    public void ValidarBloques_AceptaBloquesSeguidosYLaMismaHoraEnOtroDia() => ReglasCita.ValidarBloques(
    [
        new() { Dia = DayOfWeek.Monday, HoraInicio = new(8, 0), HoraFin = new(12, 0) },
        new() { Dia = DayOfWeek.Monday, HoraInicio = new(12, 0), HoraFin = new(14, 0) },
        new() { Dia = DayOfWeek.Tuesday, HoraInicio = new(8, 0), HoraFin = new(12, 0) }
    ]);
}
