import { aMinutos, diaDeLaSemana, edad, fechaIso, hora, inicioDelDia, lunesDe, sumarDias } from './fechas';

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
