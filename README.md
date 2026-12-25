# NostalgiaTV para Jellyfin

Convierte tus series, especiales y películas en canales de televisión que nunca paran. Los canales
aparecen en **TV en vivo**, con su guía, y usan la biblioteca, los usuarios y el reproductor de Jellyfin.

Funciona con Jellyfin **10.11.x**; probado en 10.11.11 sobre Windows, con la web y la app oficial de Android TV 0.20.2. Jellyfin 12 necesita recompilarlo contra sus paquetes.

## Instalar

### Desde la web de Jellyfin

1. En **Panel de control → Plugins → Administrar repositorios**, agrega un repositorio con esta dirección:

   ```
   https://raw.githubusercontent.com/efernandobl1/JellyfinPluginNostalgiaTV/main/manifest.json
   ```

2. Instala **NostalgiaTV** desde el catálogo.
3. Reinicia Jellyfin.

### A mano, en Debian (paquete oficial)

Descarga el zip de la [última versión](https://github.com/efernandobl1/JellyfinPluginNostalgiaTV/releases/latest) y, en su carpeta:

```bash
sudo mkdir -p /var/lib/jellyfin/plugins/NostalgiaTV_0.5.0.0
sudo unzip -o nostalgiatv_0.5.0.0.zip -d /var/lib/jellyfin/plugins/NostalgiaTV_0.5.0.0
sudo chown -R jellyfin:jellyfin /var/lib/jellyfin/plugins/NostalgiaTV_0.5.0.0
sudo systemctl restart jellyfin
```

Con Docker, la carpeta es `plugins` dentro del volumen `/config`.

### A mano, en Windows

Con Jellyfin detenido, descomprime el zip en `%LOCALAPPDATA%\jellyfin\plugins\NostalgiaTV_0.5.0.0`, o en la carpeta
`plugins` de los datos del servidor si elegiste otra.

Después, abre **Panel de control → NostalgiaTV**.

## Canales

Cada canal elige series completas o por temporadas (por ejemplo, un "Simpson TV Clásico" con las temporadas 1 a 13),
especiales (temporada 0) y películas. Un canal puede contener solo especiales o solo películas.

**Películas de cada serie.** Si subes "Los Simpson: La película" a tu biblioteca de películas, los canales con Los
Simpson la incorporan solos. Se reconocen por el título y aparecen en la serie, donde puedes quitarlas una por una.

**Historia y fechas.** Cuenta qué fue el canal y cuándo existió. Se ve en los horarios, al elegir el canal, y en su
ficha de TV en vivo.

Cómo se decide qué sigue:

- Primero se sortea la serie y después el episodio. Todas tienen la misma probabilidad, tengan 20 episodios o 600.
- Ningún episodio se repite hasta que salieron todos los de su serie; ninguna película, hasta que salieron todas.
- Al empezar un ciclo nuevo, lo que salió hace poco espera. Se puede exigir un mínimo de horas sin repetir: una serie
  muy corta descansa mientras sus episodios lo cumplen, así que sale algo menos.
- Se evita repetir un episodio a una hora parecida a la de los últimos 3 días, o en el mismo día de la semana y
  hora de las últimas 5 semanas.
- Se evita emitir dos veces seguidas la misma serie.
- Especiales y películas salen a horas al azar, con un máximo por día, por semana (de lunes a domingo) y por serie al
  día, y con días de descanso antes de repetirse. Para ver una única película hasta 3 veces por semana: máximo por
  semana 3 y descanso de 1 o 2 días.
- En octubre se prefiere lo de Halloween y en diciembre lo de Navidad, según el título o las etiquetas en Jellyfin.

La programación se conserva al reiniciar. Si cambian el canal o la biblioteca, se rehace lo que aún no ha salido
cuando Jellyfin actualiza la guía: al guardar la configuración o en su tarea diaria.

**Se ve el canal, no solo el programa.** "Transmitiendo ahora" muestra el logo y el nombre del canal, y debajo lo que emite, en
todas las apps. El reproductor web los muestra junto al título. Un canal sin logo conserva la imagen del programa.

**Cuenta como visto.** Al ver el 80 % de un episodio o película en un canal, queda visto en la biblioteca de esa persona,
con cualquier app. Suma aunque cambies de canal y vuelvas, y descuenta las pausas. Ojo: "A continuación" pasa a seguir desde
ese episodio. Se apaga en **Ajustes generales**.

## 24 horas de una serie

En la web, la página de cada serie tiene un botón con forma de televisor, junto al de reproducción aleatoria:

- **Cola de episodios:** 24 horas de episodios mezclados y sin repetir, en tu reproductor. Se puede pausar y saltar. Tiene como
  máximo 200 episodios, y dura menos si la serie es más corta. No incluye especiales.
- **Canal en vivo:** crea un canal solo de esa serie, con horarios, que todos ven en TV en vivo, también en Android TV.
  Desaparece a las 24 horas, cuando nadie lo mira; pulsar otra vez el botón las renueva. Lo pueden crear los administradores y
  quien tenga permiso para administrar la TV en vivo. En la página del plugin se puede conservar.

## Episodios dobles

Muchas caricaturas traen varias historias por episodio, y Jellyfin muestra solo el título de una. Con **Completar los episodios
dobles** (en Ajustes generales, apagado de fábrica) se leen del nombre del archivo al escanear la biblioteca:

| Archivo | Título |
| --- | --- |
| `Serie.S01E02.Bubblestand._.Ripped.Pants.1080p.mkv` | Bubblestand / Ripped Pants |
| `01 El Gran Problema - El Video Juego.mkv` | El Gran Problema / El Video Juego |
| `S01E02A.mkv` y `S01E02B.mkv`, o `2A` y `2B` | Burbujas (A) y Pantalones rotos (B) |

- Separan títulos ` - `, ` _ `, ` / `, ` + `, ` , ` (con espacio antes) y `;`. "Parte 2" no cuenta como otro título.
- Si el título de Jellyfin ya nombra todas las historias, se queda. Para que no toque uno, bloquea el campo del título.
- También numera los archivos como `01 Título` en carpetas `Temporada 1` o `S01`, que Jellyfin deja sin número, y vuelve a buscar
  sus datos.
- Las bases en línea suelen numerar cada historia: el segundo archivo de Bob Esponja no es el episodio 2, sino el 4 y el 5. El
  plugin compara los títulos de la temporada, en tu idioma y en inglés, y corrige número, títulos, descripción e imagen. No importa
  que tus archivos sigan otro orden (`02 Tutu… - Postres…` es el 5 y el 6), ni alguna errata.
- Un archivo que la base no tiene en esa temporada, como una película o un episodio de otra, va después del último: con su título,
  y sin la descripción de otro. Si no reconoce al menos la mitad de la temporada, deja los números como están.
- Entiende `07-08-09 ¡Abra Catástrofe!`, y no confunde el 2 de `05 La Casa Del Horror En 2-d` con el episodio.
- Para revisar una serie que ya estaba en la biblioteca, usa **Actualizar metadatos → Buscar metadatos faltantes** en su menú.
- Un archivo con varias historias sigue siendo un solo episodio: Jellyfin no puede dividirlo sin cortar el video.

## Horarios sobre el video

Mientras ves un canal en la web, el botón de horarios (o la tecla `G`) muestra la programación de 7 días encima del
video, que sigue reproduciéndose. Permite buscar en el día (Enter salta a la siguiente coincidencia), resaltar especiales
y películas, y cambiar de canal con un clic en lo que está al aire. Se cierra con Esc, con `G` o tocando el video.
También funciona con flechas, para controles remotos.

## Control de TV

El botón **Control de TV** del reproductor web, y el teclado, cambian de canal como un televisor: un instante de nieve y el número
en la esquina.

| Tecla | Qué hace |
| --- | --- |
| Re Pág y Av Pág | Canal siguiente y anterior |
| Los números | Va a ese canal. Enter evita la espera |
| `0` | Vuelve al canal que veías antes |

El panel también permite:

- **Ver desde el inicio:** abre completo, desde tu biblioteca, el episodio que está al aire.
- **Apagar al terminar este programa:** avisa un minuto antes, y se puede cancelar.
- **Logo en la esquina:** lo quita o lo pone, en ese navegador.

## Logo y "A continuación…"

El logo del canal queda semitransparente en una esquina, dentro del cuadro del programa aunque sea 4:3. Entre programas, ocho
segundos anuncian lo que sigue, con el logo, el color del canal y la imagen de la serie. Es tiempo propio de la programación: no
tapa ni corta nada. Se apaga por canal, en Mezcla. Las dos cosas también salen en Android TV y las demás apps.

## Imagen CRT

El botón **CRT** del reproductor imita un televisor de tubo: líneas con intensidad y separación ajustables, curvatura,
bordes oscuros y animación. Trae tres estilos listos: Suave, Normal y Fuerte. La separación va de 1 a 5; en 1 las líneas
están lo más juntas posible, una oscura y una clara. De fábrica vienen al 20 % y con separación 1. Cada navegador recuerda sus ajustes.

También está en cualquier serie o película, apagado hasta que lo enciendas. Cada serie guarda el suyo, aparte del de los canales.
Fuera de los canales solo funciona en la web: las demás apps reciben el archivo original, sin nada dibujado. Para verla
con CRT en Android TV, crea su canal de 24 horas.

## Android TV, móvil y otras apps

La web recibe el video limpio y cada persona maneja los horarios y el CRT desde el reproductor. Las apps con interfaz
propia no admiten botones de un plugin, así que reciben todo dibujado en el video:

- **Horarios:** al sintonizar y al empezar cada programa, una franja muestra unos segundos qué hay ahora y qué sigue.
- **Imagen CRT:** las mismas líneas, curvatura y bordes oscuros, sin la animación.
- **Logo del canal:** en la esquina, semitransparente.

**Para cambiarlos sin salir del canal**, abre el menú de subtítulos del reproductor (botón **CC**): ahí están encender o
apagar el CRT, cuatro intensidades, la separación de las líneas, la curvatura, los bordes, el logo y la franja de horarios. El canal se
corta un momento y vuelve con el cambio. Cada dispositivo recuerda lo suyo; "Restablecer" vuelve a los valores iniciales,
que se eligen en **Ajustes generales**, en la página del plugin. A 480p solo hay dos separaciones, las que se ven parejas
en un televisor. La opción "Ninguno" del menú no cambia nada.

Está probado en Android TV. Otras apps muestran el mismo menú si permiten elegir subtítulos en vivo.

La app de Android TV trae además su propia guía sobre el video: pulsa OK y elige el botón con forma de lista, junto a pausa.

Los espectadores de un canal que eligen imágenes distintas, o que lo ven en la web y en una app, usan una codificación
por cada imagen.

## Compartir canales

**Exportar** genera un archivo `.nostalgiatv.json` con todo lo del canal: ajustes, historia, logo, la programación de
los próximos 7 días y las series y películas que necesita (título, año, temporadas e identificadores de TheTVDB, TMDB e
IMDb). No incluye videos ni rutas de tu servidor. Un logo que sea una dirección web viaja como dirección.

**Importar canales** los trae de la lista de este repositorio, del enlace de un archivo en cualquier repositorio público
de GitHub o de tu equipo. La descarga la hace tu navegador. Luego busca cada título en tu biblioteca, por identificador y luego por título y año. Lo que falta queda
marcado en el canal, con enlaces para identificarlo, y se incorpora solo cuando lo agregas a Jellyfin.

La programación importada se emite una vez, en el mismo día de la semana y hora local del original, aunque el archivo sea
viejo. Los episodios que faltan se rellenan con otros y recuperan su lugar si los agregas durante esa semana. Después, el
canal sigue con su propia mezcla. "Volver a barajar" descarta la programación importada.

**Actualizar.** Un canal importado de GitHub se puede actualizar desde ahí, en su página o en la lista. Cambian sus series,
películas, mezcla, logo e historia; se conservan nombre, número y audio preferido.

### Canales listos para importar

En **Importar canales** aparecen los de la carpeta [`examples/`](examples): cuatro canales con lo que se veía en Guatemala: señales de cable para México, Centroamérica o
toda Latinoamérica. Cada uno incluye logo, historia, fechas, series, temporadas y películas.

| N.º | Canal | Etapa | Series | Películas |
| --- | --- | --- | --- | --- |
| 1 | Cartoon Network City (Latinoamérica) | enero de 2005 a agosto de 2010 | 67 | 7 |
| 2 | Nickelodeon (México y Centroamérica) | febrero de 2000 a diciembre de 2004 | 40 | 7 |
| 3 | Simpson Clásicos (Latinoamérica) | temporadas 1 a 13 | 1 | 1 |
| 4 | Jetix (Centroamérica) | agosto de 2004 a julio de 2009 | 63 | 37 |

- Fuentes: los estrenos de [Nickelodeon](https://www.anmtvla.com/2024/12/nickelodeon-latinoamerica-cumple-28-anos.html)
  y [Jetix](https://www.anmtvla.com/2023/05/todas-las-series-estrenadas-en-jetix.html) en Latinoamérica, la
  [programación de Cartoon Network de agosto de 2005](https://www.anmtvla.com/2025/01/nostalgia-programacion-cartoon-network.html)
  y su [lista de series](https://cartoonnetwork.fandom.com/es/wiki/Programas_emitidos_en_Cartoon_Network_Latinoamérica), y
  las [películas de Jetix](https://en.wikipedia.org/wiki/List_of_programs_broadcast_by_Jetix).
- La lista sale de `examples/index.json`; un canal nuevo necesita su archivo y su entrada ahí.
- Las fuentes suelen dar el horario de la zona sur; de Guatemala no se encontró ninguna parrilla.
- Las temporadas se cortan donde terminaba la etapa, y el corte es aproximado en algunas series.
- Fuera: bloques preescolares y parte del anime nocturno, como Naruto.
- Identificadores de Wikidata, comprobados en TheTVDB. Logos de Wikimedia Commons; las marcas son de sus dueños.

## Emisión

Todo se convierte al mismo formato (H.264 y AAC, 16:9), así el cambio de episodio no se nota. Solo se codifica mientras
alguien mira, y los espectadores de un canal comparten la codificación. Usa la aceleración por hardware elegida
en Jellyfin y pasa a software si falla. Si un archivo falta o está dañado, otros programas del canal ocupan su hueco y el
resto del horario no se mueve. Si no se puede leer ninguno, sale una carta de ajuste y se vuelve a intentar cada minuto.

No se emiten discos (ISO, BDMV) ni archivos `.strm`. Los canales no se pueden pausar a largo plazo ni grabar.

## Pendiente

Anuncios y bumpers: todavía no existen. El emisor ya une archivos distintos en una sola señal, que es lo que necesitan.

## Desarrollo

`dotnet test` ejecuta las pruebas, y GitHub también en cada cambio. La página de configuración no puede usar `${...}`: Jellyfin lo interpreta como
una clave de traducción.

## Publicar una versión

1. Cambia `Version` en el `.csproj` y el texto de novedades en `empaquetar.ps1`.
2. Ejecuta `empaquetar.ps1`: genera el zip en `dist` y actualiza `manifest.json`.
3. Crea en GitHub la versión `v<versión>` con ese mismo zip y sube `manifest.json`. La suma de verificación debe coincidir.

## Licencia

GPL-3.0, como las bibliotecas de Jellyfin que usa. El repositorio no incluye videos, logos ni música de ningún canal.

La franja de horarios usa la fuente VT323, con licencia SIL Open Font (`Streaming/Fonts/OFL.txt`).
