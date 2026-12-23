import { Component } from '@angular/core';

/** Visible en todas las páginas: en una demo pública, cualquiera puede leer lo que otra persona escriba. */
@Component({
  selector: 'app-aviso-demo',
  template: `<p><strong>Demo con datos ficticios.</strong> No ingreses datos reales: otras personas pueden verlos y se borran sin aviso.</p>`,
  styles: `
    p {
      margin: 0;
      padding: 0.4rem 1rem;
      font-size: 0.875rem;
      text-align: center;
      color: #3d2c00;
      background: #ffe9a8;
    }
  `,
})
export class AvisoDemo {}
