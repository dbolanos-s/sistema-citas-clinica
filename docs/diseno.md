# Diseño de Cabida

Por qué la interfaz es así: qué hacen los sistemas reales, qué hueco dejan y cómo lo cubre este proyecto.

![Logo de Cabida](marca/cabida.png)

## Comparación con sistemas reales

Revisión del 22-12-2026, a partir de las páginas y guías públicas de cada producto. No se probaron con una cuenta: puede haber funciones que esas páginas no mencionan.

| Sistema | Qué ofrece | Qué se tomó | Qué no resuelve, según lo que publica |
|---|---|---|---|
| [Jane](https://jane.app/guide/using-automatic-wait-list-notifications) | Al cancelar, marca el espacio en la agenda y busca en la lista de espera quién cabe | Tratar el espacio libre como algo visible y con acciones | [Solo cuenta la duración de la cita cancelada](https://jane.app/guide/wait-list-notifications-faq-troubleshooting-feature-development), no el tiempo libre de al lado. Depende de que haya gente en la lista |
| [Cliniko](https://www.cliniko.com/features/appointments/) | Calendario parecido a los conocidos, lista de espera, reprogramar con facilidad, versión móvil | Un día por médico, fácil de reconocer | Describe llenar el espacio desde la lista de espera, no adelantando citas ya reservadas |
| [AgendaPro](https://agendapro.com/es/agenda-medica) | Todos los médicos en una vista, WhatsApp, pagos e IA. Presente en Latinoamérica | Todo el consultorio en una sola pantalla | Se centra en captar y recordar. No muestra cómo se ve el tiempo libre |
| [MediRecords](https://support.medirecords.com/hc/en-us/articles/17248547947279-Appointments-Searching-for-Available-Times) | Panel que busca la siguiente hora libre por médico o grupo | Una lista de espacios junto a la agenda | Sirve para quien ya busca una hora; no avisa de lo que se está perdiendo |

**Conclusión.** Todos dibujan las citas y dejan el tiempo libre en blanco. Pero una cita ya reservada no necesita atención, y una hora vacía sí: si nadie la llena, se pierde.

## Lo que distingue a Cabida

**El tiempo libre es el protagonista.** Las citas son tranquilas y los huecos van resaltados, como con marcador sobre papel.

1. **Huecos completos.** Si se cancela una cita de 30 minutos y al lado había 45 libres, muestra un solo hueco de 1 h 15 min. Ahí caben citas que en 30 minutos no cabrían.
2. **Adelantar citas.** Propone citas de los próximos 30 días del mismo médico que caben en el hueco. Primero las que más lo aprovechan y, si empatan, las de quien más días gana. No necesita una lista de espera.
3. **La persona decide.** Nunca mueve una cita sola: muestra el teléfono y espera a que el paciente acepte.
4. **La semana de un vistazo.** Cada día muestra cuánto tiene ocupado y cuánto libre, y sirve para navegar.
5. **Lo urgente primero.** Lo que se liberó por una cancelación encabeza la lista.

Todo usa la API que ya existía. Al adelantar, el servidor vuelve a comprobar las reglas: si otra persona ocupó el hueco, lo rechaza y la cita original no cambia.

## Nombre y logo

**Cabida** es el espacio que tiene algo para contener, y *dar cabida* es hacer sitio a alguien. Es lo que hace una recepcionista todo el día. Es corta, se escribe como suena y no promete nada médico.

El símbolo es una **C con forma de columna de agenda**. El bloque amarillo es la cita que entra en su hueco. En la pantalla de ingreso, ese bloque se desliza hasta su sitio una sola vez.

> Una búsqueda en la web no encontró otro software de citas con ese nombre. **No es una revisión de marca registrada**: antes de usarlo de forma comercial hay que consultar al SENADI.

Archivos: [símbolo en SVG](marca/simbolo.svg) y [logo en PNG](marca/cabida.png).

## Sistema visual

| Color | Valor | Uso |
|---|---|---|
| Genciana | `#35197a` | Marca, navegación y botones principales |
| Cita | `#5534a5` | Tiempo ocupado |
| Marcador | `#ffd83d` | Tiempo libre recién liberado, y nada más que tiempo libre |
| Hueco | `#fff7d1` | Tiempo libre |
| Fondo | `#f0eef7` | Fondo de la aplicación |
| Alerta | `#b3173a` | Errores, cancelar y la hora actual |

El violeta viene de la genciana, un antiséptico de botiquín, y se aparta del azul y el verde habituales en salud. Frente al amarillo, su opuesto, lo libre y lo ocupado se distinguen al instante.

**Tipografía:** Archivo, una sola familia de ancho variable. Expandida para la marca y los títulos; algo más estrecha en las citas, para que quepan los nombres.

**Formularios:** se abren en un panel lateral, no en el centro, para no tapar toda la agenda.

**En el teléfono:** la navegación baja al alcance del pulgar y cada médico pasa a ser una lista de citas y huecos en orden.

**Accesibilidad:** el color nunca va solo, los huecos dicen siempre "libres" y su duración. axe no detecta problemas en las pantallas probadas. Falta una revisión con lector de pantalla.

## Límites

- No se probó con recepcionistas. Que esta agenda ayude a llenar más horas es una hipótesis, no un resultado medido.
- Avisar al paciente es una llamada: no envía WhatsApp ni correos.
- No hay registro de a quién se llamó y dijo que no.
- Solo propone citas del mismo médico.
