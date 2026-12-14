# SOK — System Optimization Key

[![CI](https://github.com/EdgarAdrian2004/sok/actions/workflows/ci.yml/badge.svg)](https://github.com/EdgarAdrian2004/sok/actions/workflows/ci.yml)

Aplicación de escritorio Windows (C# .NET 8 + WPF + MVVM) que unifica las herramientas de optimización del sistema operativo en una sola interfaz, pensada para equipos con recursos limitados.

Proyecto de titulación (TAP) — **Edgar Adrian Flores Herrera**
IESTP "Trujillo" — Diseño y Programación Web

**Estado:** Sprints 1 a 5 y auditoría técnica completados. Bloque D en curso: el instalador se genera automáticamente en CI.

## Módulos

| Módulo | Descripción |
| --- | --- |
| Panel de control | Estado del sistema en tiempo real (CPU, RAM, disco, servicios) |
| Telemetría y privacidad | Desactivación de telemetrías de Windows y «Privacidad máxima» |
| Servicios | Gestión de servicios no esenciales y perfiles Gamer / Ofimático |
| Memoria RAM | Medidor en tiempo real, liberación manual y liberación por umbral |
| Respaldos | Respaldos de registro y servicios con integridad SHA-256 y restauración |
| Perfiles | Perfiles de optimización con exportación / importación en JSON |
| Tutorial | Guía paso a paso para usuarios sin conocimientos técnicos |

**Regla de oro:** toda acción que modifique la configuración persistente del sistema genera un respaldo primero.

## Arquitectura

Cuatro capas con dependencias unidireccionales:

```
SOK.UI → SOK.Infrastructure → SOK.Application → SOK.Domain
```

| Capa | Responsabilidad |
| --- | --- |
| `SOK.Domain` | Entidades, enumeraciones e interfaces. Sin dependencias externas. |
| `SOK.Application` | Servicios y lógica de aplicación. |
| `SOK.Infrastructure` | Persistencia SQLite, servicios de Windows, Win32 P/Invoke. |
| `SOK.UI` | Interfaz WPF con patrón MVVM. |

## Stack tecnológico

- C# .NET 8 + WPF
- MVVM con CommunityToolkit.Mvvm
- SQLite (Microsoft.Data.Sqlite)
- Markdig (renderizado Markdown del tutorial)
- PowerShell 7
- Win32 P/Invoke

## Requisitos

**Para usar SOK**

- Windows 10 o 11 (x64)
- Permisos de administrador (la aplicación modifica el registro y servicios del sistema)

**Para desarrollar**

- .NET 8 SDK
- Visual Studio 2022 (opcional)
- Inno Setup 6 (solo para generar el instalador)

## Instalación

La versión distribuible es **autocontenida**: incluye el runtime de .NET 8 y no requiere instalarlo en el equipo destino. El instalador se publica como artefacto `instalador-sok` en cada ejecución del workflow de CI.

Para generarlo localmente:

```powershell
./scripts/installer.ps1
```

El resultado queda en `artifacts/installer/SOK-Setup-1.0.0-x64.exe`. Al desinstalar, SOK pregunta si se desean eliminar la base de datos, la bitácora y los respaldos de `%LOCALAPPDATA%\SOK`; por defecto los conserva.

## Estructura del repositorio

```
src/        código de las cuatro capas
docs/       diagramas UML y diseño de base de datos
installer/  script de Inno Setup para el instalador
scripts/    compilación, pruebas, publicación e instalador
*.md        documentación del proyecto
```

## Integración continua

El workflow `.github/workflows/ci.yml` se ejecuta en cada push y en cada pull request dirigido a `main`:

1. Instala el SDK de .NET 8.
2. Restaura los paquetes de la solución.
3. Compila `SOK.sln` en configuración `Release`.
4. Ejecuta las 198 pruebas (unitarias y de integración) y publica el resumen y el archivo TRX como artefacto.
5. Instala Inno Setup y genera el instalador autocontenido.
6. Publica el instalador como artefacto `instalador-sok` (14 días de retención).

## Documentación

- `PLAN_MAESTRO_PROYECTO_SOK.md` — fuente única de verdad del proyecto
- `docs/uml/` — diagramas de casos de uso (general + 8 sub-diagramas), diagramas de clases (paquetes + 5 capas) y diagramas de secuencia (respaldo completo y actualización del panel)
- `docs/uml/mapa-conceptual-graphify.md` — mapa de entidades y dependencias reales del código (1503 nodos y 4116 aristas al cierre del Sprint 5)
- `docs/db/` — diseño de base de datos: DDL verificado, modelo entidad-relación y documento de diseño
- `docs/tutorial/steps/` — contenido Markdown de los ocho pasos del tutorial integrado
- `docs/capturas/` — evidencia visual de la aplicación en ejecución
- `docs/bitacora-sprint-1.md`, `docs/bitacora-sprint-2.md`, `docs/bitacora-sprint-3.md`, `docs/bitacora-sprint-4.md` y `docs/bitacora-sprint-5.md` — bitácoras de los sprints completados
