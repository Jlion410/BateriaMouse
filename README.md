# BateriaMouse

Programa mínimo para Windows que muestra en la bandeja del sistema el **porcentaje de batería de un mouse inalámbrico Logitech** (probado con el **G305 LIGHTSPEED**).

- El icono de la bandeja es el propio número (por ejemplo `90`). Al pasar el cursor por encima aparece "Batería del mouse: 90%".
- Clic derecho → **Salir**. No tiene más opciones.
- No necesita Logitech G HUB, aunque puede funcionar junto con él.

## Descarga y uso

1. Descarga `BateriaMouse.exe` desde la sección **[Releases](../../releases)**.
2. Guárdalo en una carpeta fija, por ejemplo `C:\Programas\BateriaMouse\`.
3. Ábrelo con doble clic. No muestra ninguna ventana: solo aparece el número en la bandeja del sistema, junto al reloj.

Si no ves el icono, ve a **Configuración → Personalización → Barra de tareas → Otros iconos de la bandeja del sistema** y activa *BateriaMouse*.

### Aviso "Windows protegió su PC"

El ejecutable no tiene firma digital, así que la primera vez Windows SmartScreen puede bloquearlo. Pulsa **Más información → Ejecutar de todas formas**. Si prefieres no confiar en un `.exe` descargado, puedes revisar el código y compilarlo tú mismo (ver más abajo).

## Iniciar automáticamente con Windows

**Opción fácil:** pulsa `Win + R`, escribe `shell:startup` y pulsa Enter. En la carpeta que se abre, crea un acceso directo a `BateriaMouse.exe`.

**Opción con PowerShell** (cambia la ruta por la tuya):

```powershell
Set-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'BateriaMouse' -Value '"C:\Programas\BateriaMouse\BateriaMouse.exe"'
```

Para quitarlo del inicio:

```powershell
Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'BateriaMouse'
```

## Requisitos y compatibilidad

- **Windows 10 u 11.** En Windows 7 u 8 funciona si está instalado .NET Framework 4.
- **Mouse Logitech inalámbrico** conectado por receptor LIGHTSPEED, Unifying o Bolt (y probablemente también por cable o Bluetooth) que informe el porcentaje de batería mediante HID++ 2.0 (features `0x1004` *Unified Battery* o `0x1000` *Battery Status*).
  - Probado: **G305**.
  - Los modelos que solo informan el **voltaje** (feature `0x1001`) no están soportados y mostrarán `--`.
- Si en el mismo receptor tienes conectado otro dispositivo Logitech con batería (por ejemplo un teclado), puede que muestre la batería del primero que encuentre.

## Qué significa lo que ves

| Icono | Significado |
|---|---|
| `90` en blanco (o negro con tema claro) | Batería actual |
| `90` en gris | Último valor conocido; el mouse está apagado, dormido o desconectado |
| `--` | Todavía no se ha podido leer ningún mouse |

El programa consulta la batería cada 5 minutos. Si no obtiene respuesta, vuelve a intentarlo cada minuto. También la consulta al volver de la suspensión.

## Consumo de recursos

- Ejecutable de unos 15 KB, sin dependencias externas.
- Unos 2 MB de RAM en el Administrador de tareas y 0 % de CPU entre consultas.
- Usa directamente la API de Windows (sin WinForms ni WPF) y libera la memoria que no necesita después de cada lectura.

## Compilar desde el código

No hace falta instalar nada: se usa el compilador de C# que ya incluye Windows.

1. Descarga o clona este repositorio.
2. Ejecuta `compilar.cmd`.
3. Se genera `BateriaMouse.exe` en la misma carpeta.

## Cómo funciona

Busca entre los dispositivos HID de Logitech (VID `046D`) la interfaz del protocolo **HID++** (página de uso `0xFF00`, uso `0x0002`). Después pregunta a cada dispositivo emparejado si tiene la función de batería y la consulta. Todo está en un único archivo, [`BateriaMouse.cs`](BateriaMouse.cs).

---

Proyecto independiente, sin relación con Logitech. "Logitech", "G305" y "LIGHTSPEED" son marcas de sus respectivos dueños.
