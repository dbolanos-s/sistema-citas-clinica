import { HttpParams } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';

import { hora } from './fechas';
import { Sesion } from './modelos';
import { SesionService } from './sesion.service';

const CLAVE = 'agenda-clinica.sesion';
const sesion: Sesion = {
  token: 't', expiraEn: '2099-01-01T00:00:00Z', zonaHoraria: 'Asia/Tokyo',
  usuario: { id: 1, nombreCompleto: 'Ana', correo: 'ana@example.com', rol: 'Recepcion', medicoId: null },
};
const LAS_NUEVE_EN_TOKIO = '2027-01-04T00:00:00Z';

describe('SesionService', () => {
  beforeEach(() => sessionStorage.clear());

  it('al ingresar, las horas pasan a la zona que dice la API', () => {
    TestBed.inject(SesionService).iniciar(sesion);
    expect(hora(LAS_NUEVE_EN_TOKIO)).toBe('09:00');
  });

  it('al recargar la página recupera la sesión y su zona', () => {
    sessionStorage.setItem(CLAVE, JSON.stringify({ ...sesion, zonaHoraria: 'America/Guayaquil' }));
    expect(TestBed.inject(SesionService).vigente()).toBe(true);
    expect(hora(LAS_NUEVE_EN_TOKIO)).toBe('19:00');
  });

  it.each([
    ['de una versión anterior, sin zona', JSON.stringify({ ...sesion, zonaHoraria: undefined })],
    ['dañada', '{'],
  ])('pide ingresar otra vez si la sesión guardada está %s', (_, guardada) => {
    sessionStorage.setItem(CLAVE, guardada);
    expect(TestBed.inject(SesionService).vigente()).toBe(false);
  });

  it('cada rol tiene sus permisos', () => {
    const servicio = TestBed.inject(SesionService);
    const permisos = (rol: Sesion['usuario']['rol']) => {
      servicio.iniciar({ ...sesion, usuario: { ...sesion.usuario, rol } });
      return [servicio.gestionaCitas(), servicio.veHistorial(), servicio.esAdministrador(), servicio.esMedico()];
    };
    expect(permisos('Administrador')).toEqual([true, true, true, false]);
    expect(permisos('Recepcion')).toEqual([true, false, false, false]);
    expect(permisos('Medico')).toEqual([false, true, false, true]);
  });
});

/** En una URL, "+" significa espacio: sin codificarlo, la API no entendería la fecha. */
it('un desfase positivo viaja bien en la URL', () =>
  expect(new HttpParams({ fromObject: { desde: '2027-01-04T00:00:00+09:00' } }).toString()).toContain('%2B09:00'));
