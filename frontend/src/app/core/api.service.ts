import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';

import {
  BloqueHorario, CambiosMedico, Cita, DatosPaciente, EntradaHistorial, Espacio, Medico, NuevaCita,
  NuevaEntrada, NuevoMedico, Paciente, Pagina, Sesion,
} from './modelos';

/** Todas las llamadas a la API. Devuelve promesas para poder usar async/await. */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly http = inject(HttpClient);

  ingresar = (correo: string, contrasena: string) =>
    una(this.http.post<Sesion>('/api/auth/login', { correo, contrasena }));

  // Pacientes
  pacientes = (buscar: string, pagina = 1, tamano = 10) =>
    una(this.http.get<Pagina<Paciente>>('/api/pacientes', { params: { buscar, pagina, tamano } }));
  paciente = (id: number) => una(this.http.get<Paciente>(`/api/pacientes/${id}`));
  crearPaciente = (datos: DatosPaciente) => una(this.http.post<Paciente>('/api/pacientes', datos));
  actualizarPaciente = (id: number, datos: DatosPaciente & Pick<Paciente, 'version'>) =>
    una(this.http.put<Paciente>(`/api/pacientes/${id}`, datos));

  // Historial
  historial = (pacienteId: number) =>
    una(this.http.get<EntradaHistorial[]>(`/api/pacientes/${pacienteId}/historial`));
  agregarHistorial = (pacienteId: number, datos: NuevaEntrada) =>
    una(this.http.post<EntradaHistorial>(`/api/pacientes/${pacienteId}/historial`, datos));

  // Médicos
  medicos = (incluirInactivos = false) =>
    una(this.http.get<Medico[]>('/api/medicos', { params: { incluirInactivos } }));
  crearMedico = (datos: NuevoMedico) => una(this.http.post<Medico>('/api/medicos', datos));
  actualizarMedico = (id: number, datos: CambiosMedico) => una(this.http.put<Medico>(`/api/medicos/${id}`, datos));
  horarios = (medicoId: number) => una(this.http.get<BloqueHorario[]>(`/api/medicos/${medicoId}/horarios`));
  guardarHorarios = (medicoId: number, bloques: BloqueHorario[]) =>
    una(this.http.put<BloqueHorario[]>(`/api/medicos/${medicoId}/horarios`, { bloques }));
  disponibilidad = (medicoId: number, fecha: string, duracion: number, excluirCitaId?: number) =>
    una(
      this.http.get<Espacio[]>(`/api/medicos/${medicoId}/disponibilidad`, {
        params: { fecha, duracion, ...(excluirCitaId && { excluirCitaId }) },
      }),
    );

  // Citas
  citas = (desde: string, hasta: string) => una(this.http.get<Cita[]>('/api/citas', { params: { desde, hasta } }));
  cita = (id: number) => una(this.http.get<Cita>(`/api/citas/${id}`));
  reservar = (datos: NuevaCita) => una(this.http.post<Cita>('/api/citas', datos));
  reprogramar = (id: number, inicio: string, duracionMinutos: number) =>
    una(this.http.put<Cita>(`/api/citas/${id}/reprogramar`, { inicio, duracionMinutos }));
  cancelar = (id: number, motivo: string) => una(this.http.post<Cita>(`/api/citas/${id}/cancelar`, { motivo }));
}

const una = <T>(respuesta: Observable<T>): Promise<T> => firstValueFrom(respuesta);
