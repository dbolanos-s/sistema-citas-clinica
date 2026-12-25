import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';

import { usarZona } from './fechas';
import { Rol, Sesion } from './modelos';

const CLAVE = 'agenda-clinica.sesion';

/**
 * Guarda quién inició sesión. Un signal es parecido a useState: al cambiar, se vuelve
 * a dibujar lo que lo usa. Como el servicio es único, también hace el papel de un Context.
 *
 * El token vive en sessionStorage: se borra al cerrar la pestaña, pero un script
 * malicioso (XSS) podría leerlo. La alternativa más segura es una cookie HttpOnly.
 */
@Injectable({ providedIn: 'root' })
export class SesionService {
  private readonly router = inject(Router);
  private readonly sesion = signal<Sesion | null>(leerGuardada());

  readonly usuario = computed(() => this.sesion()?.usuario ?? null);
  readonly token = computed(() => this.sesion()?.token ?? null);

  /** Recepción y administración gestionan la agenda; un médico solo la consulta. */
  readonly gestionaCitas = computed(() => this.tieneRol('Administrador', 'Recepcion'));
  readonly veHistorial = computed(() => this.tieneRol('Administrador', 'Medico'));
  readonly esAdministrador = computed(() => this.tieneRol('Administrador'));
  readonly esMedico = computed(() => this.tieneRol('Medico'));

  /** Mensaje para la página de ingreso, por ejemplo cuando la sesión vence. */
  readonly mensaje = signal('');

  vigente(): boolean {
    const s = this.sesion();
    return s !== null && new Date(s.expiraEn) > new Date();
  }

  tieneRol(...roles: Rol[]): boolean {
    const usuario = this.usuario();
    return usuario !== null && roles.includes(usuario.rol);
  }

  iniciar(sesion: Sesion): void {
    usarZona(sesion.zonaHoraria);
    sessionStorage.setItem(CLAVE, JSON.stringify(sesion));
    this.mensaje.set('');
    this.sesion.set(sesion);
  }

  cerrar(mensaje = ''): void {
    sessionStorage.removeItem(CLAVE);
    this.sesion.set(null);
    this.mensaje.set(mensaje);
    void this.router.navigateByUrl('/ingresar');
  }
}

function leerGuardada(): Sesion | null {
  try {
    const sesion = JSON.parse(sessionStorage.getItem(CLAVE) ?? 'null') as Sesion | null;
    // Una sesión guardada por una versión anterior no trae la zona: hay que ingresar otra vez.
    if (!sesion?.zonaHoraria) return null;
    usarZona(sesion.zonaHoraria);
    return sesion;
  } catch {
    return null;
  }
}
