// Mismos nombres que los DTO de la API (backend/src/SistemaCitas.Api/Dtos/Dtos.cs).

export type Rol = 'Administrador' | 'Medico' | 'Recepcion';
export type EstadoCita = 'Programada' | 'Atendida' | 'Cancelada';

export interface Usuario {
  id: number;
  nombreCompleto: string;
  correo: string;
  rol: Rol;
  medicoId: number | null;
}

export interface Sesion {
  token: string;
  expiraEn: string;
  usuario: Usuario;
  /** La de la clínica, por ejemplo "America/Guayaquil". */
  zonaHoraria: string;
}

export interface DatosPaciente {
  cedula: string;
  nombres: string;
  apellidos: string;
  fechaNacimiento: string;
  telefono: string;
  correo: string | null;
}

export interface Paciente extends DatosPaciente {
  id: number;
  /** Cambia en cada modificación. Se devuelve al guardar para no pisar el cambio de otra persona. */
  version: string;
}

export interface Pagina<T> {
  elementos: T[];
  total: number;
  pagina: number;
  tamano: number;
}

export interface Medico {
  id: number;
  nombreCompleto: string;
  correo: string;
  especialidad: string;
  registroProfesional: string;
  activo: boolean;
}

export interface NuevoMedico {
  nombreCompleto: string;
  correo: string;
  contrasena: string;
  especialidad: string;
  registroProfesional: string;
}

export type CambiosMedico = Pick<Medico, 'nombreCompleto' | 'especialidad' | 'registroProfesional' | 'activo'>;

/** dia: 0 = domingo … 6 = sábado. Horas como "08:00:00". */
export interface BloqueHorario {
  dia: number;
  horaInicio: string;
  horaFin: string;
}

export interface Espacio {
  inicio: string;
  fin: string;
}

export interface Cita {
  id: number;
  medicoId: number;
  medico: string;
  especialidad: string;
  pacienteId: number;
  paciente: string;
  inicio: string;
  fin: string;
  motivo: string;
  estado: EstadoCita;
  motivoCancelacion: string | null;
}

export interface NuevaCita {
  medicoId: number;
  pacienteId: number;
  inicio: string;
  duracionMinutos: number;
  motivo: string;
}

export interface EntradaHistorial {
  id: number;
  pacienteId: number;
  medico: string;
  especialidad: string;
  citaId: number | null;
  registradaEn: string;
  diagnostico: string;
  tratamiento: string;
  notas: string | null;
}

export interface NuevaEntrada {
  citaId: number | null;
  diagnostico: string;
  tratamiento: string;
  notas: string | null;
}
