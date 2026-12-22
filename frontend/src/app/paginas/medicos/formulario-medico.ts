import { Component, OnInit, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';

import { AvisosService } from '../../compartido/avisos.service';
import { Dialogo } from '../../compartido/dialogo';
import { ApiService } from '../../core/api.service';
import { mensajeDeError } from '../../core/errores';
import { Medico } from '../../core/modelos';

@Component({
  selector: 'app-formulario-medico',
  imports: [Dialogo, ReactiveFormsModule],
  template: `
    <app-dialogo [titulo]="medico() ? 'Editar médico' : 'Agregar médico'" (cerrado)="cerrado.emit()">
      <form [formGroup]="formulario" (ngSubmit)="guardar()" novalidate>
        <label>Nombre completo <input formControlName="nombreCompleto" maxlength="150" /></label>
        <div class="par">
          <label>Especialidad <input formControlName="especialidad" maxlength="100" /></label>
          <label>Registro profesional <input formControlName="registroProfesional" maxlength="30" /></label>
        </div>
        @if (medico()) {
          <label class="casilla"><input type="checkbox" formControlName="activo" /> Activo: puede ingresar y recibir citas</label>
        } @else {
          <div class="par">
            <label>Correo de acceso <input type="email" formControlName="correo" maxlength="200" autocomplete="off" /></label>
            <label>
              Contraseña inicial
              <input type="password" formControlName="contrasena" maxlength="100" autocomplete="new-password" aria-describedby="ayuda-clave" />
              <small id="ayuda-clave">10 caracteres como mínimo.</small>
            </label>
          </div>
        }
        @if (error()) {
          <p class="error" role="alert">{{ error() }}</p>
        }
        <div class="acciones">
          <button type="button" class="boton-claro" (click)="cerrado.emit()">Volver</button>
          <button type="submit" class="boton" [disabled]="enviando()">{{ enviando() ? 'Guardando…' : 'Guardar médico' }}</button>
        </div>
      </form>
    </app-dialogo>
  `,
})
export class FormularioMedico implements OnInit {
  private readonly api = inject(ApiService);
  private readonly avisos = inject(AvisosService);

  readonly medico = input<Medico>();
  readonly cerrado = output<void>();
  readonly guardado = output<void>();

  protected readonly enviando = signal(false);
  protected readonly error = signal('');
  protected readonly formulario = inject(FormBuilder).nonNullable.group({
    nombreCompleto: ['', Validators.required],
    especialidad: ['', Validators.required],
    registroProfesional: ['', Validators.required],
    correo: ['', [Validators.required, Validators.email]],
    contrasena: ['', [Validators.required, Validators.minLength(10)]],
    activo: [true],
  });

  ngOnInit(): void {
    const m = this.medico();
    if (m) {
      this.formulario.patchValue(m);
      this.formulario.controls.contrasena.disable(); // Al editar no se cambia la contraseña.
    }
  }

  protected async guardar(): Promise<void> {
    if (this.formulario.invalid) {
      this.formulario.markAllAsTouched();
      this.error.set('Revisa los campos marcados: faltan datos o el formato no es válido.');
      return;
    }
    this.enviando.set(true);
    this.error.set('');
    try {
      const { nombreCompleto, especialidad, registroProfesional, correo, contrasena, activo } = this.formulario.getRawValue();
      const comunes = { nombreCompleto, especialidad, registroProfesional };
      const actual = this.medico();
      await (actual
        ? this.api.actualizarMedico(actual.id, { ...comunes, activo })
        : this.api.crearMedico({ ...comunes, correo, contrasena }));
      this.avisos.mostrar(actual ? 'Médico guardado.' : 'Médico guardado. Ahora define su horario.');
      this.guardado.emit();
    } catch (e) {
      this.error.set(mensajeDeError(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
