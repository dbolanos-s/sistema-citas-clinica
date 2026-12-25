import { HttpErrorResponse } from '@angular/common/http';

import { mensajeDeError } from './errores';

const respuesta = (status: number, error: unknown = null) => mensajeDeError(new HttpErrorResponse({ status, error }));

describe('mensajeDeError', () => {
  it.each([0, 502, 504])('con estado %i dice que no hay conexión', (estado) => expect(respuesta(estado)).toContain('No hay conexión'));
  it('explica el límite de intentos', () => expect(respuesta(429)).toContain('Demasiados intentos'));
  it('muestra el motivo que da la API', () => expect(respuesta(409, { detail: 'Ya existe.' })).toBe('Ya existe.'));
  it('une los errores de validación, y van antes que el detalle', () =>
    expect(respuesta(400, { detail: 'General', errors: { cedula: ['Uno.'], correo: ['Dos.'] } })).toBe('Uno. Dos.'));
  it('sin detalle, usa un texto general según el estado', () => {
    expect(respuesta(403)).toContain('Tu rol');
    expect(respuesta(500)).toContain('El servidor no pudo');
  });
  it('un error que no viene de la API no muestra detalles técnicos', () =>
    expect(mensajeDeError(new TypeError('x is undefined'))).not.toContain('undefined'));
});
