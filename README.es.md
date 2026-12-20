<p align="center">
  <img src="icon.png" width="112" alt="Icono de DiskPilot">
</p>

<h1 align="center">DiskPilot: limpiador de disco portable y analizador de espacio para Windows y Linux</h1>

<p align="center">
  Descubre qué ocupa espacio en tu disco C, elimina archivos basura, encuentra archivos duplicados<br>
  y mueve cachés grandes a otra unidad. Funciona en Windows 10 y 11 y en Linux sin instalación.
</p>

<p align="center">
  <a href="README.md">English</a> · <a href="README.fa.md">فارسی</a> · <b>Español</b> · <a href="README.tr.md">Türkçe</a>
</p>

---

## Descargar y ejecutar, sin instalación

DiskPilot es un único archivo `.exe` de menos de 1 MB.

1. Descarga `DiskPilot.exe` desde la [página de Releases](https://github.com/rezakm/diskpilot/releases).
2. Haz doble clic en él.

Puedes guardarlo en cualquier carpeta o en una memoria USB. Para quitarlo, borra el archivo (consulta [Qué guarda en tu equipo](#qué-guarda-en-tu-equipo)).

**Requisitos en Windows:** Windows 11 de 64 bits, o Windows 10 de 64 bits versión 1903 o posterior. Estas versiones ya incluyen .NET Framework 4.8, lo único que DiskPilot necesita.

> **SmartScreen de Windows:** el archivo todavía no está firmado digitalmente, así que Windows puede mostrar «Windows protegió su PC» la primera vez. Descárgalo solo desde este repositorio. Después elige **Más información → Ejecutar de todas formas**, o compílalo tú mismo a partir del código fuente.

Si prefieres una instalación normal, usa `DiskPilot-Setup.exe`. Instala el programa para el usuario actual sin permisos de administrador y añade accesos directos en el menú Inicio y el escritorio, además de un desinstalador.

## Linux (Ubuntu y otros escritorios), beta

> La edición para Linux es nueva y todavía es una beta. Se ha probado en Ubuntu 24.04, pero aún no en muchos escritorios. Busca la versión marcada como *Pre-release* e [informa de los problemas](https://github.com/rezakm/diskpilot/issues), por favor.

La edición para Linux tiene las mismas páginas e idiomas y está pensada para Ubuntu Desktop y otras distribuciones Intel/AMD de 64 bits con GNOME, KDE u otro escritorio. Incluye .NET, así que no hay que instalar nada más.

- **Portable:** descarga `DiskPilot-x86_64.AppImage` desde la [página de Releases](https://github.com/rezakm/diskpilot/releases), permite su ejecución e inícialo:

  ```bash
  chmod +x DiskPilot-x86_64.AppImage
  ./DiskPilot-x86_64.AppImage
  ```

- **Ubuntu, Debian, Mint:** instala el archivo `.deb` con `sudo apt install ./diskpilot_*_amd64.deb`.

Qué cambia en Linux:

- La limpieza reconoce paquetes de APT o DNF, registros de systemd, registros antiguos, revisiones de Snap, cachés de Flatpak y la papelera.
- DiskPilot se ejecuta como usuario normal. Para los archivos del sistema, el propio sistema te pide la contraseña.
- No se toca la caché de los programas que están abiertos.
- Al mover una carpeta queda un enlace simbólico, y la unidad de destino debe usar un sistema de archivos de Linux como ext4 o Btrfs.
- No se incluyen las herramientas exclusivas de Windows, como reconstruir el índice de búsqueda.

## Funciones

| Página | Qué puedes hacer |
|---|---|
| **Panel** | Ver de un vistazo las unidades, la memoria y el procesador, además de la salud del disco: temperatura, horas de uso y vida restante del SSD |
| **Análisis de espacio** | Analizar rápidamente una unidad completa, explorar las carpetas y los archivos más grandes, verlos en un mapa de rectángulos y descubrir qué ha crecido hace poco |
| **Limpieza** | Eliminar archivos temporales, restos de Windows Update, volcados de memoria y cachés de navegadores, aplicaciones y herramientas de desarrollo. Cada elemento está marcado como *Seguro* o *Precaución* |
| **Archivos duplicados** | Encontrar archivos con contenido idéntico y enviar las copias sobrantes a la Papelera de reciclaje |
| **Limpieza de proyectos** | Encontrar carpetas que se pueden regenerar (`node_modules`, `.venv`, `bin`/`obj`, `target`, `build`…) en proyectos que no has tocado en un tiempo; ver el uso de Docker y compactar los discos virtuales de WSL y Docker |
| **Mover a otra unidad** | Mover cachés y SDK (npm, pip, uv, Gradle, NuGet, Android SDK, modelos de LM Studio…) a otra unidad. En la ruta original queda una unión (junction) para que los programas sigan funcionando, y puedes devolverlo todo a su sitio |
| **Rendimiento** | Activar o desactivar programas de inicio, liberar memoria, cambiar el plan de energía y ejecutar herramientas de mantenimiento de Windows |
| **Programas instalados** | Ver los programas por su tamaño real en disco y abrir su propio desinstalador |
| **Ajustes y registro** | Elegir el tema oscuro o claro, programar la limpieza automática, enviar los archivos eliminados a la Papelera de reciclaje y revisar el registro de lo que ha hecho la aplicación |

Un icono opcional en la bandeja del sistema puede avisarte cuando queda poco espacio, cuando el espacio libre baja de golpe o cuando se acumulan archivos basura.

**Idiomas:** español, inglés, persa y turco vienen incluidos. Puedes [añadir otro](#añadir-un-idioma) sin volver a compilar la aplicación.

## Seguridad

- No se elimina nada hasta que lo seleccionas e inicias la limpieza. La limpieza automática está desactivada de forma predeterminada y solo afecta a los elementos marcados como *Seguro*.
- La limpieza nunca sigue uniones ni enlaces simbólicos, y omite los archivos en uso.
- **De forma predeterminada, los archivos se eliminan definitivamente.** Activa *Eliminación reversible* en los ajustes para enviarlos a la Papelera de reciclaje.
- Una carpeta no se mueve mientras un programa la está usando. Si la copia falla, la carpeta original vuelve a su lugar.
- Desactivar un programa de inicio usa el mismo mecanismo que el Administrador de tareas. No se borra nada.
- DiskPilot se inicia sin permisos de administrador. Algunos elementos, como los archivos temporales de Windows y TRIM, los necesitan; para ellos usa el botón **Ejecutar como administrador**.

Algunas herramientas de mantenimiento cambian el propio Windows, por ejemplo al desactivar la hibernación o limitar el espacio de los puntos de restauración. Lee la descripción antes de ejecutarlas y guarda una copia de seguridad de tus archivos importantes.

## Privacidad

DiskPilot no tiene anuncios, cuentas ni telemetría. La aplicación solo se conecta a internet cuando pulsas **Buscar una versión nueva**, que consulta en GitHub el número de la última versión.

## Qué guarda en tu equipo

- Ajustes: `HKEY_CURRENT_USER\Software\DiskPilot`
- Historial de análisis y registros: `%LOCALAPPDATA%\DiskPilot`

Si activaste la limpieza automática o el inicio con Windows, desactívalos antes de borrar la aplicación.

## Preguntas frecuentes

### ¿Cómo veo qué ocupa espacio en mi disco C?

Abre **Análisis de espacio**, elige la unidad y pulsa **Iniciar análisis**. DiskPilot muestra las carpetas y los archivos más grandes en una lista y en un mapa. A partir del segundo análisis también puedes ver qué carpetas han crecido.

### ¿Cómo libero espacio en disco en Windows?

Empieza por los elementos marcados como *Seguro* en **Limpieza** y después revisa **Archivos duplicados** y **Programas instalados**. Si programas, **Limpieza de proyectos** suele ser lo que más espacio libera.

### ¿Puedo mover la caché de npm, pip, Gradle o NuGet a otra unidad?

Sí. Abre **Mover a otra unidad**, elige la unidad de destino y pulsa **Mover**. El destino debe ser una unidad NTFS. Tus herramientas siguen funcionando porque la ruta original apunta a la nueva ubicación.

### ¿Cómo reduzco un disco virtual de WSL o Docker (VHDX)?

Estos archivos no se reducen al borrar los datos que contienen. Ejecuta DiskPilot como administrador, abre **Limpieza de proyectos** y pulsa **Compactar**. WSL y Docker Desktop se cierran durante el proceso.

## Compilar desde el código fuente

Necesitas Windows y el [SDK de .NET](https://dotnet.microsoft.com/download) 6 o posterior.

```powershell
git clone https://github.com/rezakm/diskpilot.git
cd diskpilot
powershell -ExecutionPolicy Bypass -File .\tools\build.ps1
```

El script crea `dist\DiskPilot.exe` (la aplicación portable) y `dist\DiskPilot-Setup.exe` (el instalador).

| Ruta | Contenido |
|---|---|
| `Core/` | Análisis, limpieza, traslado de carpetas, duplicados, salud del disco, programación de tareas y demás lógica |
| `Pages/` | Las páginas WPF |
| `setup/` | El instalador para el usuario actual |
| `tools/` | Scripts de compilación, firma, icono y traducción |
| `linux/` | La edición para Linux (.NET 10 y Avalonia) con su propio `build.sh` y sus pruebas |

Para crear los paquetes de Linux en Linux, con el SDK de .NET 10 y [appimagetool](https://github.com/AppImage/appimagetool/releases):

```bash
cd linux
APPIMAGETOOL=/path/to/appimagetool-x86_64.AppImage ./build.sh
```

## Añadir un idioma

1. En **Acerca de y comentarios**, elige **Crear archivo de plantilla para traducir a otro idioma**. Se crea `lang\template.txt` junto a la aplicación.
2. Haz una copia y ponle como nombre el código del idioma, por ejemplo `de.txt`.
3. Configura `@name` y `@rtl`, y traduce las líneas que empiezan por `<`.
4. Reinicia DiskPilot. Lo que no hayas traducido se muestra en inglés.

Para incluir una traducción dentro de la aplicación, añádela a `tools/strings/` con el mismo orden de líneas que `fa.txt`, ejecuta `tools/make-strings.ps1` y registra el idioma en `Core/Loc.cs`.

## Contribuir

Los informes de errores, las ideas y las traducciones son bienvenidos en [Issues](https://github.com/rezakm/diskpilot/issues). Las contribuciones se aceptan bajo la licencia indicada a continuación.

## Licencia

Copyright (c) 2026 Reza Kane

DiskPilot es software libre y de código abierto bajo la [GNU General Public License v3.0](LICENSE). Puedes usarlo, estudiarlo, modificarlo y compartirlo. Si distribuyes DiskPilot o una versión modificada, debes conservar los avisos de copyright y de licencia, facilitar el código fuente y usar la misma licencia.

El software se ofrece sin ninguna garantía.
