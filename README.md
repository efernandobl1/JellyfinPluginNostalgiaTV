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

- Nada se repite hasta que salió todo lo demás de su tipo. Episodios, especiales y películas llevan ciclos separados.
- Al empezar un ciclo nuevo, lo que salió hace poco espera. Se puede exigir un mínimo de horas sin repetir.
- Se evita repetir un episodio a una hora parecida a la de los últimos 3 días, o en el mismo día de la semana y
  hora de las últimas 5 semanas.
- Se evita emitir dos veces seguidas la misma serie.
- Especiales y películas salen a horas al azar, con un máximo por día, por semana (de lunes a domingo) y por serie al
  día, y con días de descanso antes de repetirse. Para ver una única película hasta 3 veces por semana: máximo por
  semana 3 y descanso de 1 o 2 días.
- En octubre se prefiere lo de Halloween y en diciembre lo de Navidad, según el título o las etiquetas en Jellyfin.

La programación se conserva al reiniciar. Si cambian el canal o la biblioteca, se rehace lo que aún no ha salido
cuando Jellyfin actualiza la guía: al guardar la configuración o en su tarea diaria.

## Horarios sobre el video

Mientras ves un canal en la web, el botón de horarios (o la tecla `G`) muestra la programación de 7 días encima del
video, que sigue reproduciéndose. Permite buscar en el día (Enter salta a la siguiente coincidencia), resaltar especiales
y películas, y cambiar de canal con un clic en lo que está al aire. Se cierra con Esc, con `G` o tocando el video.
También funciona con flechas, para controles remotos.

## Imagen CRT

El botón **CRT** del reproductor imita un televisor de tubo: líneas con intensidad y separación ajustables, curvatura,
bordes oscuros y animación. Trae tres estilos listos: Suave, Normal y Fuerte. La separación va de 1 a 5; en 1 las líneas
están lo más juntas posible, una oscura y una clara. Solo se aplica a estos canales, y cada navegador recuerda sus ajustes.

## Android TV, móvil y otras apps

La web recibe el video limpio y cada persona maneja los horarios y el CRT desde el reproductor. Las apps con interfaz
propia no admiten botones de un plugin, así que reciben ambas cosas dibujadas en el video:

- **Horarios:** al sintonizar y al empezar cada programa, una franja muestra unos segundos qué hay ahora y qué sigue.
- **Imagen CRT:** las mismas líneas, curvatura y bordes oscuros, sin la animación.

**Para cambiarlos sin salir del canal**, abre el menú de subtítulos del reproductor (botón **CC**): ahí están encender o
apagar el CRT, cuatro intensidades, la separación de las líneas, la curvatura, los bordes y la franja de horarios. El canal se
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

**Importar** busca cada título en tu biblioteca, por identificador y luego por título y año. Lo que falta queda
marcado en el canal, con enlaces para identificarlo, y se incorpora solo cuando lo agregas a Jellyfin.

La programación importada se emite una vez, en el mismo día de la semana y hora local del original, aunque el archivo sea
viejo. Los episodios que faltan se rellenan con otros y recuperan su lugar si los agregas durante esa semana. Después, el
canal sigue con su propia mezcla. "Volver a barajar" descarta la programación importada.

### Cartoon Network City (Latinoamérica)

`canales/cartoon-network-city-latinoamerica.nostalgiatv.json` trae 36 series de la etapa City de la señal latinoamericana.

- Base: la [programación de agosto de 2005](https://www.anmtvla.com/2025/01/nostalgia-programacion-cartoon-network.html)
  publicada por ANMTV, que corresponde al horario de la zona sur, no al de México.
- Agregadas por ser de la misma etapa: Campamento Lazlo, Juniper Lee, Loonatics, Ben 10, Johnny Test, Robotboy y Samurai Jack.
- Fuera: bloques preescolares, anime nocturno de Toonami y cortos clásicos (Tom y Jerry, Looney Tunes).
- Samurai Jack, Winx, Johnny Test y Pokémon están limitadas a sus primeras temporadas; el corte es aproximado.
- Identificadores tomados de Wikidata.

## Emisión

Todo se convierte al mismo formato (H.264 y AAC, 16:9), así el cambio de episodio no se nota. Solo se codifica mientras
alguien mira, y los espectadores de un canal comparten la codificación. Usa la aceleración por hardware elegida
en Jellyfin y pasa a software si falla. Un archivo dañado se reemplaza por una carta de ajuste.

No se emiten discos (ISO, BDMV) ni archivos `.strm`. Los canales no se pueden pausar a largo plazo ni grabar.

## Pendiente

Anuncios y bumpers: todavía no existen. El emisor ya une archivos distintos en una sola señal, que es lo que necesitan.

## Desarrollo

`dotnet test` ejecuta las pruebas. La página de configuración no puede usar `${...}`: Jellyfin lo interpreta como
una clave de traducción.

## Publicar una versión

1. Cambia `Version` en el `.csproj` y el texto de novedades en `empaquetar.ps1`.
2. Ejecuta `empaquetar.ps1`: genera el zip en `dist` y actualiza `manifest.json`.
3. Crea en GitHub la versión `v<versión>` con ese mismo zip y sube `manifest.json`. La suma de verificación debe coincidir.

## Licencia

GPL-3.0, como las bibliotecas de Jellyfin que usa. El repositorio no incluye videos, logos ni música de ningún canal.

La franja de horarios usa la fuente VT323, con licencia SIL Open Font (`Streaming/Fonts/OFL.txt`).
