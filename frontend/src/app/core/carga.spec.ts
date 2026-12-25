import { Carga } from './carga';

describe('Carga', () => {
  it('avisa mientras carga y entrega los datos', async () => {
    const carga = new Carga<number>();
    const pendiente = carga.ejecutar(() => Promise.resolve(7));
    expect(carga.cargando()).toBe(true);
    await pendiente;
    expect([carga.datos(), carga.cargando(), carga.error()]).toEqual([7, false, '']);
  });

  it('si falla, no lanza el error: lo guarda como texto y quita los datos viejos', async () => {
    const carga = new Carga<number>();
    await carga.ejecutar(() => Promise.resolve(7));
    await carga.ejecutar(() => Promise.reject(new Error('x')));
    expect([carga.datos(), carga.cargando()]).toEqual([null, false]);
    expect(carga.error()).toContain('Ocurrió un error');
  });

  it('una respuesta vieja que llega tarde no reemplaza a la nueva', async () => {
    const carga = new Carga<string>();
    let responderVieja!: (valor: string) => void;
    const vieja = carga.ejecutar(() => new Promise((listo) => (responderVieja = listo)));
    await carga.ejecutar(() => Promise.resolve('nueva'));
    responderVieja('vieja');
    await vieja;
    expect(carga.datos()).toBe('nueva');
  });
});
