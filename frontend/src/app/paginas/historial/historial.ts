import { Component, OnInit, inject, input, numberAttribute, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';

import { AvisosService } from '../../compartido/avisos.service';
import { ApiService } from '../../core/api.service';
import { Carga } from '../../core/carga';
import { mensajeDeError } from '../../core/errores';
import { diaLargo, edad, fechaSimple, hora } from '../../core/fechas';
import { Cita, EntradaHistorial, Paciente } from '../../core/modelos';
import { SesionService } from '../../core/sesion.service';

@Component({
  selector: 'app-historial',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    @if (datos.error()) {
      <div class="error" role="alert">
        <p>{{ datos.error() }}</p>
        <a class="boton-claro" routerLink="/pacientes">Volver a pacientes</a>
      </div>
    } @else if (!datos.datos()) {
      <p class="cargando" role="status">Cargando el historial…</p>
    } @else if (datos.datos(); as d) {
      <a routerLink="/pacientes">Volver a pacientes</a>
      <h1 class="nombre">{{ d.paciente.nombres }} {{ d.paciente.apellidos }}</h1>
      <p class="datos">{{ edad(d.paciente.fechaNacimiento) }} años, nació el {{ fechaSimple(d.paciente.fechaNacimiento) }}. Cédula {{ d.paciente.cedula }}.</p>

      <div class="historial" [class.con-formulario]="sesion.esMedico()">
        <section aria-labelledby="titulo-entradas">
          <h2 id="titulo-entradas">Historial clínico</h2>
          @for (e of d.entradas; track e.id) {
            <article class="entrada">
              <p class="fecha">{{ diaLargo(e.registradaEn) }}</p>
              <div>
                <h3>{{ e.diagnostico }}</h3>
                <p class="ayuda">{{ e.medico }}, {{ e.especialidad }}</p>
                <p><strong>Tratamiento:</strong> {{ e.tratamiento }}</p>
                @if (e.notas) {
                  <p><strong>Notas:</strong> {{ e.notas }}</p>
                }
              </div>
            </article>
          } @empty {
            <p class="vacio">Este paciente aún no tiene entradas.</p>
          }
        </section>

        @if (sesion.esMedico()) {
          <section class="panel" aria-labelledby="titulo-nueva">
            <h2 id="titulo-nueva">{{ d.cita ? 'Registrar atención' : 'Agregar entrada' }}</h2>
            @if (d.cita; as c) {
              <p>Cita del {{ diaLargo(c.inicio) }} a las {{ hora(c.inicio) }}. Al guardar quedará como atendida.</p>
            }
            <form [formGroup]="formulario" (ngSubmit)="guardar()" novalidate>
              <label>Diagnóstico <input formControlName="diagnostico" maxlength="500" /></label>
              <label>Tratamiento <textarea formControlName="tratamiento" rows="3" maxlength="1000"></textarea></label>
              <label>Notas (opcional) <textarea formControlName="notas" rows="3" maxlength="2000"></textarea></label>
              <p class="ayuda">Una entrada guardada no se puede editar ni borrar.</p>
              @if (error()) {
                <p class="error" role="alert">{{ error() }}</p>
              }
              <button type="submit" class="boton" [disabled]="enviando()">{{ enviando() ? 'Guardando…' : 'Guardar entrada' }}</button>
            </form>
          </section>
        }
      </div>
    }
  `,
  styles: `
    .nombre { margin-top: 0.75rem; }
    .datos { margin: 0.35rem 0 0; color: var(--texto-suave); }
    .entrada { display: grid; grid-template-columns: 9rem 1fr; gap: 0.25rem 1.5rem; padding: 1.25rem 0; border-top: 1px solid var(--borde); }
    .entrada p { margin: 0.35rem 0 0; }
    .entrada .fecha { margin: 0; font-weight: 600; line-height: 1.35; }
    .entrada .fecha::first-letter { text-transform: uppercase; }
    .entrada h3 { font-size: 1.1875rem; line-height: 1.3; }
    @media (max-width: 720px) { .entrada { grid-template-columns: 1fr; } }
  `,
})
export class Historial implements OnInit {
  private readonly api = inject(ApiService);
  private readonly avisos = inject(AvisosService);
  protected readonly sesion = inject(SesionService);

  /** De la ruta /pacientes/:id/historial?cita=… */
  readonly id = input.required({ transform: numberAttribute });
  readonly cita = input<string>();

  protected readonly edad = edad;
  protected readonly hora = hora;
  protected readonly diaLargo = diaLargo;
  protected readonly fechaSimple = fechaSimple;
  protected readonly datos = new Carga<{ paciente: Paciente; entradas: EntradaHistorial[]; cita: Cita | null }>();
  protected readonly enviando = signal(false);
  protected readonly error = signal('');
  protected readonly formulario = inject(FormBuilder).nonNullable.group({
    diagnostico: ['', Validators.required],
    tratamiento: ['', Validators.required],
    notas: [''],
  });

  ngOnInit(): void {
    void this.cargar();
  }

  private cargar(): Promise<void> {
    const citaId = Number(this.cita()) || null;
    return this.datos.ejecutar(async () => {
      const [paciente, entradas, cita] = await Promise.all([
        this.api.paciente(this.id()),
        this.api.historial(this.id()),
        citaId && this.sesion.esMedico() ? this.api.cita(citaId) : null,
      ]);
      return { paciente, entradas, cita: cita?.estado === 'Programada' ? cita : null };
    });
  }

  protected async guardar(): Promise<void> {
    if (this.formulario.invalid) {
      this.formulario.markAllAsTouched();
      this.error.set('Escribe el diagnóstico y el tratamiento.');
      return;
    }
    this.enviando.set(true);
    this.error.set('');
    try {
      const v = this.formulario.getRawValue();
      await this.api.agregarHistorial(this.id(), { ...v, notas: v.notas || null, citaId: this.datos.datos()?.cita?.id ?? null });
      this.formulario.reset();
      this.avisos.mostrar('Entrada guardada.');
      await this.cargar();
    } catch (e) {
      this.error.set(mensajeDeError(e));
    } finally {
      this.enviando.set(false);
    }
  }
}
