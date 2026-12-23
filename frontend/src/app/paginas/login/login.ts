import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';

import { ApiService } from '../../core/api.service';
import { mensajeDeError } from '../../core/errores';
import { SesionService } from '../../core/sesion.service';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule],
  template: `
    <section class="ingreso">
      <h1>Agenda clínica</h1>
      <p>Citas, pacientes e historial en un solo lugar. Todos los datos son ficticios.</p>
      <form [formGroup]="formulario" (ngSubmit)="ingresar()" novalidate>
        <label>
          Correo
          <input type="email" formControlName="correo" autocomplete="username" />
        </label>
        <label>
          Contraseña
          <input type="password" formControlName="contrasena" autocomplete="current-password" />
        </label>
        @if (error() || sesion.mensaje(); as texto) {
          <p class="error" role="alert">{{ texto }}</p>
        }
        @if (tarda()) {
          <p role="status">El servidor estaba en reposo y está despertando. Puede tardar un minuto.</p>
        }
        <button type="submit" class="boton" [disabled]="enviando()">
          {{ enviando() ? 'Ingresando…' : 'Ingresar' }}
        </button>
      </form>
    </section>
  `,
})
export class Login {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  protected readonly sesion = inject(SesionService);
  protected readonly enviando = signal(false);
  protected readonly tarda = signal(false);
  protected readonly error = signal('');
  protected readonly formulario = inject(FormBuilder).nonNullable.group({
    correo: ['', [Validators.required, Validators.email]],
    contrasena: ['', Validators.required],
  });

  protected async ingresar(): Promise<void> {
    if (this.formulario.invalid) {
      this.error.set('Escribe un correo válido y tu contraseña.');
      return;
    }
    this.enviando.set(true);
    this.error.set('');
    // En la nube, la base se pausa cuando nadie la usa. Sin este aviso parecería que la página se colgó.
    const reloj = setTimeout(() => this.tarda.set(true), 4000);
    try {
      const { correo, contrasena } = this.formulario.getRawValue();
      this.sesion.iniciar(await this.api.ingresar(correo, contrasena));
      await this.router.navigateByUrl('/agenda');
    } catch (e) {
      this.error.set(mensajeDeError(e));
    } finally {
      clearTimeout(reloj);
      this.tarda.set(false);
      this.enviando.set(false);
    }
  }
}
