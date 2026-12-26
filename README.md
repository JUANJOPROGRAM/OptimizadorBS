# Optimizador BS

App de Windows para que BlueStacks 4 y 5 vayan más fluidos con un botón. Hecha con WinUI 3 y controles de cristal líquido.

## Instalar

1. Descarga `OptimizadorBS-win-Setup.exe` de [Lanzamientos](https://github.com/JUANJOPROGRAM/OptimizadorBS/releases/latest).
2. Ábrelo. La app no está firmada, así que Windows puede mostrar un aviso azul: **Más información > Ejecutar de todas formas**.

Necesita Windows 10 (2004) o posterior, de 64 bits. Se actualiza desde **Acerca de**.

## Qué hace

Tú eliges cada cosa y la app muestra cada paso mientras lo hace:

- Activa el plan de energía de alto rendimiento y mide la velocidad real de la CPU antes y después.
- Hace que Windows use la gráfica dedicada con BlueStacks.
- Ajusta núcleos, RAM, FPS, resolución, OpenGL o Vulkan y texturas ASTC.
- Cierra programas que elijas, como Steam, Epic Games u OneDrive. Nunca Discord, Spotify ni el navegador.
- Detiene temporalmente servicios que elijas, como Windows Search. Pide permiso de administrador.

**Deshacer** devuelve los valores originales. La app no desactiva el antivirus ni otras protecciones de Windows, no fuerza el cierre de BlueStacks y no se queda en segundo plano.

Los FPS dependen del juego y del equipo: no hay un resultado garantizado.

## Estado

| Edición | Ajustes | Probado |
|---|---|---|
| BlueStacks 5 | Todos | Sí, con la 5.21 |
| BlueStacks 5 de MSI | Todos | Solo con pruebas simuladas |
| BlueStacks 4 | Núcleos, RAM, FPS y resolución, si existen | Solo con pruebas simuladas |

## Desarrollo

Hace falta el SDK de .NET 10. No hace falta Visual Studio.

```powershell
dotnet test tests/OptimizadorBS.Tests
dotnet build src/OptimizadorBS.App
./publicar.ps1            # crea el instalador en Releases/
./publicar.ps1 -Subir     # además publica el lanzamiento en GitHub
```

La versión se cambia en `Directory.Build.props`.

Proyecto independiente, sin relación con BlueStacks ni now.gg.
