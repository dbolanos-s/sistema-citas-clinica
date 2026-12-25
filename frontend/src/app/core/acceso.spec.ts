import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';

import { autenticacionInterceptor } from './autenticacion.interceptor';
import { requiereRol, requiereSesion } from './guardias';
import { Sesion } from './modelos';
import { SesionService } from './sesion.service';

// Guardias e interceptor. Son comodidad, no seguridad: quien de verdad decide es la API.

@Component({ template: '' })
class Vacia {}

const sesion = (rol: Sesion['usuario']['rol'], expiraEn = '2099-01-01T00:00:00Z'): Sesion => ({
  token: 'mi-token', expiraEn, zonaHoraria: 'America/Guayaquil',
  usuario: { id: 1, nombreCompleto: 'Ana', correo: 'ana@example.com', rol, medicoId: null },
});

beforeEach(() => {
  sessionStorage.clear();
  TestBed.configureTestingModule({
    providers: [
      provideRouter([
        { path: 'ingresar', component: Vacia },
        { path: 'agenda', component: Vacia, canActivate: [requiereSesion] },
        { path: 'historial', component: Vacia, canActivate: [requiereRol('Medico', 'Administrador')] },
      ]),
      provideHttpClient(withInterceptors([autenticacionInterceptor])),
      provideHttpClientTesting(),
    ],
  });
});

describe('guardias', () => {
  const abrir = async (ruta: string) => {
    const router = TestBed.inject(Router);
    await router.navigateByUrl(ruta);
    return router.url;
  };

  it('sin sesión lleva a ingresar', async () => expect(await abrir('/agenda')).toBe('/ingresar'));
  it('con la sesión vencida, también', async () => {
    TestBed.inject(SesionService).iniciar(sesion('Medico', '2020-01-01T00:00:00Z'));
    expect(await abrir('/agenda')).toBe('/ingresar');
  });
  it('deja pasar solo a los roles indicados', async () => {
    TestBed.inject(SesionService).iniciar(sesion('Recepcion'));
    expect(await abrir('/historial')).toBe('/agenda');
    TestBed.inject(SesionService).iniciar(sesion('Medico'));
    expect(await abrir('/historial')).toBe('/historial');
  });
});

describe('interceptor', () => {
  const pedir = (url: string) => {
    const respuesta = firstValueFrom(TestBed.inject(HttpClient).get(url));
    return { respuesta, llamada: TestBed.inject(HttpTestingController).expectOne(url) };
  };

  it('envía el token a la API y a nadie más', () => {
    TestBed.inject(SesionService).iniciar(sesion('Medico'));
    expect(pedir('/api/citas').llamada.request.headers.get('Authorization')).toBe('Bearer mi-token');
    expect(pedir('https://otro.example.com/api/').llamada.request.headers.has('Authorization')).toBe(false);
  });

  it('un 401 cierra la sesión y lo explica; un 403 no', async () => {
    const servicio = TestBed.inject(SesionService);
    servicio.iniciar(sesion('Medico'));

    const sinPermiso = pedir('/api/medicos');
    sinPermiso.llamada.flush(null, { status: 403, statusText: 'Forbidden' });
    await expect(sinPermiso.respuesta).rejects.toMatchObject({ status: 403 });
    expect(servicio.token()).toBe('mi-token');

    const vencida = pedir('/api/citas');
    vencida.llamada.flush(null, { status: 401, statusText: 'Unauthorized' });
    await expect(vencida.respuesta).rejects.toMatchObject({ status: 401 });
    expect([servicio.token(), servicio.mensaje()]).toEqual([null, 'Tu sesión terminó. Ingresa de nuevo.']);
  });
});
