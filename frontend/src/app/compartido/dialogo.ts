import { AfterViewInit, Component, ElementRef, OnDestroy, input, output, viewChild } from '@angular/core';

/**
 * Ventana modal sobre el elemento nativo <dialog>, que ya resuelve la accesibilidad:
 * retiene el foco y se cierra con Escape. <ng-content /> equivale a {children} en React.
 */
@Component({
  selector: 'app-dialogo',
  template: `
    <dialog #dialogo aria-labelledby="titulo-dialogo" (close)="cerrado.emit()">
      <header>
        <h2 id="titulo-dialogo">{{ titulo() }}</h2>
        <button type="button" class="boton-icono" aria-label="Cerrar" (click)="dialogo.close()">✕</button>
      </header>
      <ng-content />
    </dialog>
  `,
})
export class Dialogo implements AfterViewInit, OnDestroy {
  readonly titulo = input.required<string>();
  readonly cerrado = output<void>();
  private readonly elemento = viewChild.required<ElementRef<HTMLDialogElement>>('dialogo');
  private readonly focoAnterior = document.activeElement as HTMLElement | null;

  ngAfterViewInit(): void {
    this.elemento().nativeElement.showModal();
  }

  ngOnDestroy(): void {
    this.focoAnterior?.focus(); // Devuelve el foco al botón que abrió la ventana.
  }
}
