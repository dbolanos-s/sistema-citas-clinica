import { Component, input } from '@angular/core';

/**
 * Símbolo de Cabida: la C es la columna de una agenda y el bloque es la cita que entra en su hueco.
 * El nombre se escribe aparte, así que el dibujo es decorativo para los lectores de pantalla.
 */
@Component({
  selector: 'app-simbolo',
  template: `
    <svg viewBox="4 4 42 40" aria-hidden="true" [class.entra]="animado()">
      <path d="M41 9H17a8 8 0 0 0-8 8v14a8 8 0 0 0 8 8h24" fill="none" stroke="currentColor" stroke-width="10" />
      <rect class="bloque" x="25" y="17" width="21" height="14" rx="2.5" />
    </svg>
  `,
  styles: `
    :host { display: block; }
    svg { display: block; width: 100%; height: auto; overflow: visible; }
    .bloque { fill: var(--resaltador); }
    .entra .bloque { animation: entrar 0.7s 0.25s cubic-bezier(0.2, 0.9, 0.3, 1) backwards; }
    @keyframes entrar { from { transform: translateX(3.5rem); opacity: 0; } }
    @media (prefers-reduced-motion: reduce) { .entra .bloque { animation: none; } }
  `,
})
export class Simbolo {
  readonly animado = input(false);
}
