import { Injectable, signal } from '@angular/core';

/** Mensaje breve de confirmación, que también leen los lectores de pantalla. */
@Injectable({ providedIn: 'root' })
export class AvisosService {
  readonly texto = signal('');
  private temporizador?: ReturnType<typeof setTimeout>;

  mostrar(texto: string): void {
    clearTimeout(this.temporizador);
    this.texto.set(texto);
    this.temporizador = setTimeout(() => this.texto.set(''), 5000);
  }
}
