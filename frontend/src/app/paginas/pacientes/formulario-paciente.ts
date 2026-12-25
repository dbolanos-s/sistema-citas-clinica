import { Component, OnInit, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';

import { AvisosService } from '../../compartido/avisos.service';
import { Dialogo } from '../../compartido/dialogo';
import { ApiService } from '../../core/api.service';
import { mensajeDeError } from '../../core/errores';
import { fechaIso } from '../../core/fechas';
import { Paciente } from '../../core/modelos';

@Component({
  selector: 'app-formulario-paciente',
  imports: [Dialogo, ReactiveFormsModule],
  template: `
    <app-dialogo [titulo]="paciente() ? 'Editar paciente' : 'Agregar paciente'" (cerrado)="cerrado.emit()">
      <form [formGroup]="formulario" (ngSubmit)="guardar()" novalidate>
        <div class="par">
          <label>Nombres <input formControlName="nombres" maxlength="100" /></label>
          <label>Apellidos <input formControlName="apellidos" maxlength="100" /></label>
        </div>
        <div class="par">
          <label>
            Cédula
            <input formControlName="cedula" inputmode="numeric" maxlength="10" aria-describedby="ayuda-cedula" />
            <small id="ayuda-cedula">10 dígitos. Usa solo datos ficticios.</small>
          </label>
          <label>Fecha de nacimiento <input type="date" formControlName="fechaNacimiento" [max]="hoy" /></label>
        </div>
        <div class="par">
          <label>Teléfono <input type="tel" formControlName="telefono" maxlength="20" /></label>
          <label>Correo (opcional) <input type="email" formControlName="correo" maxlength="200" /></label>
        </div>
        @if (error()) {
          <p class="error" role="alert">{{ error() }}</p>
        }
        <div class="acciones">
          <button type="button" class="boton-claro" (click)="cerrado.emit()">Volver</button>
          <button type="submit" class="boton" [disabled]="enviando()">{{ enviando() ? 'Guardando…' : 'Guardar paciente' }}</button>
        </div>
      </form>
    </app-dialogo>
  `,
})
export class FormularioPaciente implements OnInit {
  private readonly api = inject(ApiService);
  private readonly avisos = inject(AvisosService);

  readonly paciente = input<Paciente>();
  readonly cerrado = output<void>();
  readonly guardado = output<void>();

  protected readonly hoy = fechaIso();
  protected readonly enviando = signal(false);
  protected readonly error = signal('');
  protected readonly formulario = inject(FormBuilder).nonNullable.group({
    nombres: ['', Validators.required],
    apellidos: ['', Validators.required],
    cedula: ['', [Validators.required, Validators.pattern(/^[0-9]{10}$/)]],
    fechaNacimiento: ['', Validators.required],
    telefono: ['', [Validators.required, Validators.pattern(/^[0-9+ ()-]{7,20}$/)]],
    correo: ['', Validators.email],
  });

  ngOnInit(): void {
    const p = this.paciente();
    if (p) this.formulario.patchValue({ ...p, correo: p.correo ?? '' });
  }

  protected async guardar(): Promise<void> {
    if (this.formulario.invalid) {
      this.formulario.markAllAsTouched(); // Marca en rojo los campos con problemas.
      this.error.set('Revisa los campos marcados: faltan datos o el formato no es válido.');
      return;
    }
    this.enviando.set(true);
    this.error.set('');
    try {
      const valores = this.formulario.getRawValue();
      const datos = { ...valores, correo: valores.correo || null };
      const actual = this.paciente();
      await (actual ? this.api.actualizarPaciente(actual.id, { ...datos, version: actual.version }) : this.api.crearPaciente(datos));
      this.avisos.mostrar('Paciente guardado.');
      this.guardado.emit();
    } catch (e) {
      this.error.set(mensajeDeError(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
