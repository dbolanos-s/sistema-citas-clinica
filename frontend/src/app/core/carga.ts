import { signal } from '@angular/core';

import { mensajeDeError } from './errores';

/**
 * Datos + cargando + error de una consulta, como lo que devuelve useQuery en React Query.
 * Si se lanza otra consulta antes de que termine la primera, se ignora la respuesta vieja.
 *
 * Nunca falla: el error queda en su signal. Por eso se puede llamar con "void", sin esperarla.
 */
export class Carga<T> {
  readonly datos = signal<T | null>(null);
  readonly cargando = signal(false);
  readonly error = signal('');
  private turno = 0;

  async ejecutar(consulta: () => Promise<T>): Promise<void> {
    const turno = ++this.turno;
    this.cargando.set(true);
    this.error.set('');
    try {
      const datos = await consulta();
      if (turno === this.turno) this.datos.set(datos);
    } catch (e) {
      if (turno === this.turno) {
        this.datos.set(null);
        this.error.set(mensajeDeError(e));
      }
    } finally {
      if (turno === this.turno) this.cargando.set(false);
    }
  }
}
