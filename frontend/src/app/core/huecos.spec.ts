import { calcularHuecos, citasQueCaben, duracionTexto, iniciosPosibles, porUrgencia } from './huecos';
import { usarZona } from './fechas';
import { BloqueHorario, Cita, EstadoCita } from './modelos';

usarZona('America/Guayaquil');

const LUNES = '2027-01-04';
const ANTES = new Date('2027-01-01T12:00:00Z');
const manana: BloqueHorario[] = [{ dia: 1, horaInicio: '08:00:00', horaFin: '12:00:00' }];

let id = 0;
function cita(inicio: string, fin: string, estado: EstadoCita = 'Programada', fecha = LUNES, medicoId = 1): Cita {
  return {
    id: ++id, medicoId, medico: 'M', especialidad: 'E', pacienteId: 1, paciente: 'P', motivo: 'X', estado, motivoCancelacion: null,
    inicio: `${fecha}T${inicio}:00-05:00`, fin: `${fecha}T${fin}:00-05:00`,
  };
}
const huecos = (citas: Cita[], ahora = ANTES, horarios = manana) =>
  calcularHuecos(1, LUNES, horarios, citas, ahora).map((h) => `${h.inicio.slice(11, 16)}-${h.fin.slice(11, 16)}`);

describe('calcularHuecos', () => {
  it('sin citas, el bloque entero está libre', () => expect(huecos([])).toEqual(['08:00-12:00']));
  it('resta las citas, aunque lleguen desordenadas', () =>
    expect(huecos([cita('10:00', '11:00'), cita('08:30', '09:00')])).toEqual(['08:00-08:30', '09:00-10:00', '11:00-12:00']));
  it('dos citas seguidas no dejan hueco entre ellas', () =>
    expect(huecos([cita('08:00', '10:00'), cita('10:00', '12:00')])).toEqual([]));
  it('no une la mañana con la tarde', () =>
    expect(huecos([], ANTES, [...manana, { dia: 1, horaInicio: '14:00:00', horaFin: '15:00:00' }])).toEqual(['08:00-12:00', '14:00-15:00']));
  it('ignora las citas de otro médico y de otro día', () =>
    expect(huecos([cita('09:00', '10:00', 'Programada', LUNES, 2), cita('09:00', '10:00', 'Programada', '2027-01-05')])).toEqual(['08:00-12:00']));
  it('no hay huecos si ese día no atiende', () => expect(huecos([], ANTES, [{ ...manana[0], dia: 2 }])).toEqual([]));

  it('suma la cita cancelada con el tiempo libre de al lado', () => {
    const cancelada = cita('09:00', '09:30', 'Cancelada');
    const [h] = calcularHuecos(1, LUNES, manana, [cita('08:00', '09:00'), cancelada, cita('10:15', '12:00')], ANTES);
    expect(h.minutos).toBe(75);
    expect(h.liberadoPor).toEqual([cancelada]);
  });
  it('si la hora cancelada se volvió a ocupar, no hay hueco', () =>
    expect(huecos([cita('08:00', '12:00'), cita('09:00', '09:30', 'Cancelada')])).toEqual([]));

  it('no llama liberado a un hueco que solo toca la cita cancelada', () => {
    const citas = [cita('09:00', '09:30', 'Cancelada'), cita('08:00', '09:30')]; // Esa hora se volvió a ocupar.
    expect(calcularHuecos(1, LUNES, manana, citas, ANTES).map((h) => h.liberadoPor)).toEqual([[]]);
  });

  it('hoy empieza en el siguiente cuarto de hora', () => {
    expect(huecos([], new Date(`${LUNES}T09:05:00-05:00`))).toEqual(['09:15-12:00']);
    expect(huecos([], new Date(`${LUNES}T09:00:00-05:00`))).toEqual(['09:15-12:00']); // En punto ya es tarde.
  });
  it('un día pasado no tiene huecos', () => expect(huecos([], new Date('2027-01-05T12:00:00Z'))).toEqual([]));
});

describe('citasQueCaben', () => {
  const [hueco] = calcularHuecos(1, LUNES, manana, [cita('08:00', '11:15')], ANTES); // 45 minutos libres.

  it('ordena por aprovechamiento y después por días ganados', () => {
    const corta = cita('09:00', '09:15', 'Programada', '2027-01-20');
    const cercana = cita('09:00', '09:45', 'Programada', '2027-01-05');
    const lejana = cita('09:00', '09:45', 'Programada', '2027-01-11');
    expect(citasQueCaben(hueco, [corta, cercana, lejana]).map((c) => [c.cita.id, c.diasAntes])).toEqual([
      [lejana.id, 7], [cercana.id, 1], [corta.id, 16],
    ]);
  });
  it('descarta las que no caben, las del mismo día, las de otro médico y las no programadas', () =>
    expect(citasQueCaben(hueco, [
      cita('09:00', '10:00', 'Programada', '2027-01-05'),
      cita('08:00', '08:30'),
      cita('09:00', '09:30', 'Programada', '2027-01-05', 2),
      cita('09:00', '09:30', 'Cancelada', '2027-01-05'),
    ])).toEqual([]));
});

it('ofrece solo las horas en que la cita cabe completa', () => {
  const [hueco] = calcularHuecos(1, LUNES, manana, [cita('08:00', '11:00')], ANTES);
  expect(iniciosPosibles(hueco, 30).map((i) => i.slice(11, 16))).toEqual(['11:00', '11:15', '11:30']);
  expect(iniciosPosibles(hueco, 90)).toEqual([]);
});

it('pone primero lo recién liberado, aunque sea más corto', () => {
  const lista = calcularHuecos(1, LUNES, manana, [cita('08:00', '08:30', 'Cancelada'), cita('08:30', '09:00')], ANTES).sort(porUrgencia);
  expect(lista.map((h) => h.minutos)).toEqual([30, 180]);
});

it('los huecos usan la zona de la clínica, no una fija', () => {
  usarZona('Europe/Madrid');
  const [h] = calcularHuecos(1, '2027-07-05', manana, [], ANTES);
  usarZona('America/Guayaquil');
  expect(h.inicio).toBe('2027-07-05T08:00:00+02:00');
});

it('escribe las duraciones', () => expect([15, 60, 75, 0].map(duracionTexto)).toEqual(['15 min', '1 h', '1 h 15 min', '0 min']));
