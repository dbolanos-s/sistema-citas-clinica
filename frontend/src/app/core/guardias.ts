import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';

import { Rol } from './modelos';
import { SesionService } from './sesion.service';

export const requiereSesion: CanActivateFn = () =>
  inject(SesionService).vigente() || inject(Router).createUrlTree(['/ingresar']);

export const requiereRol =
  (...roles: Rol[]): CanActivateFn =>
  () =>
    inject(SesionService).tieneRol(...roles) || inject(Router).createUrlTree(['/agenda']);
