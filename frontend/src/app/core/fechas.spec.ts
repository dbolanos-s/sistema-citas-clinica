import { aMinutos, diaDeLaSemana, edad, fechaIso, hora, inicioDelDia, instante, lunesDe, sumarDias, usarZona } from './fechas';

beforeEach(() => usarZona('America/Guayaquil'));

describe('fechas de la clínica (UTC-5)', () => {
  it('muestra la hora de Guayaquil', () => expect(hora('2027-01-04T14:30:00Z')).toBe('09:30'));
  it('usa el día de Guayaquil aunque en UTC ya sea mañana', () => expect(fechaIso('2027-01-05T03:00:00Z')).toBe('2027-01-04'));
  it('la medianoche local son las 05:00 UTC', () =>
    expect(new Date(inicioDelDia('2027-01-04')).toISOString()).toBe('2027-01-04T05:00:00.000Z'));
  it('suma días al cambiar de año', () => expect(sumarDias('2026-12-31', 1)).toBe('2027-01-01'));
  it('el 4 de enero de 2027 es lunes', () => expect(diaDeLaSemana('2027-01-04')).toBe(1));
  it('la semana empieza el lunes, también para el domingo', () => {
    expect(lunesDe('2027-01-04')).toBe('2027-01-04');
    expect(lunesDe('2027-01-10')).toBe('2027-01-04');
  });
  it('la edad cambia el día del cumpleaños', () => {
    expect(edad('1990-05-10', '2027-05-09')).toBe(36);
    expect(edad('1990-05-10', '2027-05-10')).toBe(37);
  });
  it('convierte horas a minutos', () => expect(aMinutos('08:30:00')).toBe(510));
});

describe('una clínica en otra zona', () => {
  const enUtc = (fecha: string, minutos: number) => new Date(instante(fecha, minutos)).toISOString();

  it('usa el desfase de esa zona, también al este de Greenwich', () => {
    usarZona('Asia/Kolkata'); // UTC+5:30: ni negativo ni de horas enteras.
    expect(instante('2027-01-04', 570)).toBe('2027-01-04T09:30:00+05:30');
    expect(hora('2027-01-04T04:00:00Z')).toBe('09:30');
  });
  it('en UTC el desfase es cero', () => {
    usarZona('UTC');
    expect(instante('2027-01-04', 570)).toBe('2027-01-04T09:30:00+00:00');
  });
  it('sigue el horario de verano', () => {
    usarZona('Europe/Madrid');
    expect(enUtc('2027-01-04', 540)).toBe('2027-01-04T08:00:00.000Z');
    expect(enUtc('2027-07-05', 540)).toBe('2027-07-05T07:00:00.000Z');
  });
  it('acierta antes y después del cambio de hora, el mismo día', () => {
    usarZona('America/New_York'); // El 14 de marzo de 2027, a las 2:00 pasan a ser las 3:00.
    expect(instante('2027-03-14', 60)).toBe('2027-03-14T01:00:00-05:00');
    expect(instante('2027-03-14', 180)).toBe('2027-03-14T03:00:00-04:00');
    expect(inicioDelDia('2027-03-15')).toBe('2027-03-15T00:00:00-04:00');
  });
  it('si la zona no existe, avisa y conserva la anterior', () => {
    expect(() => usarZona('America/Guayakil')).toThrow(RangeError);
    expect(hora('2027-01-04T14:30:00Z')).toBe('09:30');
  });
});
