import { Component } from '@angular/core';

/** Visible en todas las páginas con sesión (la de ingreso tiene su propio texto): en una demo pública, cualquiera puede leer lo que otra persona escriba. */
@Component({
  selector: 'app-aviso-demo',
  template: `<p><strong>Demo con datos ficticios.</strong> No ingreses datos reales: otras personas pueden verlos y se borran sin aviso.</p>`,
  styles: `
    p {
      max-width: none;
      margin: 0 0 1.25rem;
      padding: 0.4rem 0.9rem;
      font-size: 0.875rem;
      background: var(--papel);
      border-radius: 8px;
    }
  `,
})
export class AvisoDemo {}
