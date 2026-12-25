import { HttpClient, HttpErrorResponse, type HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { type CanActivateFn, Router } from '@angular/router';
import { catchError, map, of, throwError } from 'rxjs';

export const signedIn: CanActivateFn = () => {
  const router = inject(Router);
  return inject(HttpClient)
    .get('/api/session')
    .pipe(
      map(() => true),
      catchError(() => of(router.parseUrl('/login'))),
    );
};

export const sessionExpired: HttpInterceptorFn = (request, next) => {
  const router = inject(Router);
  return next(request).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401 && request.url !== '/api/session') router.navigateByUrl('/login');
      return throwError(() => error);
    }),
  );
};
