# DOCUMENTACIÓN TÉCNICA Y METODOLÓGICA: DASHBOARD 3 Y DASHBOARD 4 – MÓDULO DE ANALÍTICA E INTELIGENCIA DE INVENTARIOS DE SIGIPP (PINK POODLE)

---

## 1. AUDITORÍA TÉCNICA Y DIAGNÓSTICO DEL PROYECTO (FASE 1)

### 1.1 Verificación de la Arquitectura Real en `TEST1_SIGIPP_01`
Tras auditar la totalidad del código fuente en `TEST1_SIGIPP_01`, se contrastó la referencia institucional inicial con la implementación real del sistema:

| Componente | Referencia Institucional | Implementación Real en Código (`TEST1_SIGIPP_01`) |
| :--- | :--- | :--- |
| **Framework Backend** | ASP.NET Core 9 MVC | **ASP.NET Core 8.0 (`net8.0`)** Web API + Static Files (`Program.cs`, `SIGIPP.csproj`) |
| **Motor de Base de Datos** | MongoDB Community 8 / Atlas | **SQL Server (`(local)\SQLEXPRESS`, BD `SIGIPP`)** mediante **Entity Framework Core 8.0** (`Data/03_SIGIPPContext.cs`) |
| **Frontend y Vistas** | Vistas Razor | **HTML5 + CSS3 (`styles.css`) + Vanilla ES6 JavaScript + Chart.js 4.4.0** servidos desde `wwwroot/` y enrutados en `Program.cs` (`/Dashboard` → `wwwroot/dashboard_FUNCIONAL.html`) |
| **Seguridad y Roles** | Basada en Roles | Autenticación por Cookies (`SIGIPP.Auth`) y Políticas de Autorización por Permisos (`DashboardConsulta`, `CatalogoConsulta`, `StockControl`, `AbastecimientoGestion`) en `Program.cs` |

### 1.2 Diagnóstico de los Dashboards Existentes (No Modificados)
1. **Pestaña 1 – `Dashboard General` (`#panel-general` · `GET /api/dashboard/resumen`)**:
   - **Indicadores actuales**: Valor Total del Inventario (a precio de venta), Total de Productos Activos, Alertas de Stock Mínimo (`StockActual <= StockMinimo`), Movimientos del Mes actual.
   - **Visualizaciones actuales**: Dona de cantidad de productos por categoría, barras de los 8 productos con menor stock actual vs. mínimo, tabla de 4 alertas y tabla de los últimos 5 movimientos.
   - **Diferenciación**: No posee filtros por rango de fechas, no distingue motivos de salida (ventas/grooming vs. mermas/devoluciones), no mide velocidad de rotación ni cobertura en días, ni cruza existencias contra órdenes de compra en tránsito.
2. **Pestaña 2 – `Análisis Financiero` (`#panel-financiero` · `GET /api/finanzas/resumen`)**:
   - **Indicadores actuales**: Inventario al costo (`CostoUnitario`), Costo de ventas estimado, Ventas estimadas (salidas con motivo `"venta"`), Margen bruto estimado y Margen proyectado a 90 días.
   - **Diferenciación**: Su enfoque es estrictamente monetario y contable. Los **Dashboards 3 y 4** se diseñaron con un enfoque **operacional, físico, logístico y de abastecimiento**, evitando duplicar los indicadores financieros.

### 1.3 Auditoría del Esquema de Base de Datos y Granularidad (`Models/02_Models.cs` y `Data/03_SIGIPPContext.cs`)

| Tabla SQL (`SIGIPP`) | Entidad C# | Granularidad (Qué representa cada fila) | Campos Clave Auditados |
| :--- | :--- | :--- | :--- |
| `dbo.Producto` | `Producto` | **1 fila = 1 SKU del catálogo** con su saldo físico vigente | `IdProducto`, `SKU`, `Nombre`, `IdCategoria`, `Precio`, `MargenPorcentaje`, `CostoUnitario` (calculado), `StockActual`, `StockMinimo`, `Estado` (`1`=Activo, `0`=Inactivo) |
| `dbo.Categoria` | `Categoria` | **1 fila = 1 categoría de catálogo** | `IdCategoria`, `Nombre`, `Estado` |
| `dbo.MovimientoInventario` | `MovimientoInventario` | **1 fila = 1 evento histórico de inventario** (transacción inmutable con saldo resultante) | `IdMovimiento`, `IdProducto`, `IdUsuario`, `IdProveedor`, `TipoMovimiento` (`Entrada`, `Salida`, `Ajuste`), `Cantidad`, `StockResultante`, `Motivo`, `Fecha` |
| `dbo.Proveedor` | `Proveedor` | **1 fila = 1 proveedor comercial** | `IdProveedor`, `Nombre`, `Contacto`, `Telefono`, `Email`, `Estado` |
| `dbo.OrdenCompra` | `OrdenCompra` | **1 fila = 1 cabecera de orden de compra** | `IdOrdenCompra`, `NumeroOrden`, `IdProveedor`, `IdUsuario`, `Estado` (`Pendiente`, `Parcial`, `Recibida`, `Cancelada`), `Total`, `FechaCreacion`, `FechaRecepcion` |
| `dbo.DetalleOrdenCompra` | `DetalleOrdenCompra` | **1 fila = 1 línea de producto solicitada en una OC** | `IdDetalleOrden`, `IdOrdenCompra`, `IdProducto`, `CantidadSolicitada`, `CantidadRecibida`, `CostoUnitario` |

#### Reglas de Granularidad y Clasificación de Movimientos Reales en SIGIPP
- **Prohibición de mezclar saldos y flujos**: `Producto.StockActual` es una variable de estado (saldo puntual), mientras que `MovimientoInventario.Cantidad` es una variable de flujo histórico. Nunca se suman entre sí.
- **Desglose de `Salida` según motivos reales (`07_Inventario_Salida.html`)**:
  - **Demanda Real (`EsDemandaReal = true`)**:
    1. `"Venta en Tienda"` (`EsVenta = true`)
    2. `"Servicio Estético / Grooming"` (`EsServicio = true`)
  - **Salidas Operativas No Comerciales (`EsDemandaReal = false`)**:
    3. `"Merma / Producto Dañado"`
    4. `"Devolución a Proveedor"`
    5. `"Muestra / Uso Interno"`
    6. Otros motivos operativos
- **Reconstrucción de `Ajuste` (`09_InventarioController.cs`)**:
  - Al registrar un ajuste físico, SIGIPP almacena en `Motivo` el patrón: `"Conteo previo: {stockAnterior}; diferencia {+|-}{diferencia}. {motivo}"`.
  - El controlador extrae mediante expresión regular (`diferencia\s+([+-]?\d+)`) la diferencia con signo (`DiferenciaConSigno`) para calcular con exactitud el **Movimiento Neto**.
- **Reconstrucción Histórica Exacta de Saldos Mensuales**:
  - Dado que cada fila de `dbo.MovimientoInventario` persiste `StockResultante`, el **Dashboard 4** reconstruye el stock exacto de cada producto al cierre de cada uno de los últimos 6 meses sin inventar datos.

### 1.4 Limitaciones del Modelo de Datos y Manejo Transparente
1. **Reservas de Clientes (`ReservasVigentes = 0`)**:
   - No existe una tabla de reservas o pedidos de clientes pendientes de entrega. Por tanto, se documenta explícitamente que `Stock Disponible = StockActual (Físico) - Reservas (0)`.
2. **Bodega Central Única (`Bodegas`)**:
   - No existe tabla de múltiples bodegas o sucursales; Pink Poodle Boutique opera en una **Bodega Central Única**. Para ofrecer análisis logístico real, el **Dashboard 4** desglosa la disponibilidad por **Categoría** y por **Proveedor Asociado**, cruzando además las **Unidades en Tránsito** de `dbo.OrdenCompra` (`Pendiente` / `Parcial`).
3. **Ausencia de `StockMaximo`**:
   - La tabla `dbo.Producto` posee `StockMinimo`, pero no `StockMaximo`. Cumpliendo la regla de no inventar niveles máximos ficticios, las recomendaciones de compra se denominan **`Brecha para alcanzar stock mínimo`** (`max(0, StockMinimo - StockDisponible)`) y **`Sugerencia operativa (mínimo + 1)`**, mientras que la sobrecarga se evalúa mediante baja rotación (**cobertura > 90 días o 0 salidas en el horizonte**).

---

## 2. DICCIONARIO METODOLÓGICO DE KPIS (FASE 4)

### 2.1 KPIs del Dashboard 3: `Análisis de Productos y Movimientos`

| # | Nombre del Indicador | Definición Funcional | Objetivo de Negocio | Fórmula / Lógica de Cálculo | Campos y Tablas (`SIGIPP`) | Filtros Aplicables | Unidad | Interpretación Gerencial | Limitaciones / Caso Borde Sin Datos | Ejemplo Numérico |
| :- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **D3-1** | **Productos en Catálogo** | Total de SKUs registrados que cumplen los filtros de catálogo, desglosados en activos e inactivos. | Conocer el universo de productos bajo análisis. | $\text{Total} = \text{COUNT}(IdProducto)$; Activos: $Estado = 1$; Inactivos: $Estado = 0$. | `dbo.Producto` (`IdProducto`, `Estado`, `IdCategoria`, `SKU`, `Nombre`) | Categoría, Estado del Producto, Búsqueda SKU/Nombre | Productos (SKUs) | Muestra la amplitud del catálogo evaluado. | Si el filtro no arroja productos, devuelve `0` (`0 activos · 0 inactivos`). | `42` productos (`38 activos · 4 inactivos`). |
| **D3-2** | **Productos con Movimiento** | Cantidad y porcentaje del catálogo evaluado que registró al menos 1 transacción en el período. | Medir el grado de activación operativa del catálogo. | $N_{\text{mov}} = \text{COUNT}(\text{DISTINCT } IdProducto \text{ con } TotalMovs > 0)$; $\%= (N_{\text{mov}} / \text{Total}) \times 100$. | `dbo.Producto`, `dbo.MovimientoInventario` (`IdProducto`, `Fecha`, `TipoMovimiento`, `Motivo`) | Fechas, Categoría, Estado, Tipo/Subtipo Mov., Búsqueda | Productos y `%` | Un porcentaje bajo revela capital inmovilizado en artículos sin rotación. | Si `Total = 0`, el porcentaje devuelve `0.0%` sin división por cero. | `27` productos (`64,3%` del catálogo). |
| **D3-3** | **Unidades Ingresadas (Entradas)** | Suma total de unidades físicas ingresadas al inventario y número de eventos de entrada. | Cuantificar el volumen de reabastecimiento recibido en el período. | $\sum Cantidad$ donde `TipoMovimiento == 'Entrada'`. | `dbo.MovimientoInventario` (`TipoMovimiento`, `Cantidad`, `Fecha`, `Motivo`) | Fechas, Categoría, Estado, Tipo/Subtipo Mov., Búsqueda | Unidades y Eventos | Refleja el esfuerzo de compra y recepción de órdenes de compra. | Sin entradas en el rango, muestra `0` uds (`0 registros de entrada`). | `380` uds (`19 registros de entrada`). |
| **D3-4** | **Unidades de Salida (Total y Demanda Real)** | Suma de unidades egresadas, separando la **Demanda Real** (Venta en Tienda + Grooming) de **Otras Salidas** (Mermas, Devoluciones, Uso interno). | Distinguir la tracción comercial/operativa real de las pérdidas o ajustes de salida. | $\text{Salidas} = \text{Venta} + \text{Servicio} + \text{Otras}$ según clasificación de `Motivo`. | `dbo.MovimientoInventario` (`TipoMovimiento`, `Cantidad`, `Motivo`, `Fecha`) | Fechas, Categoría, Estado, Tipo/Subtipo Mov., Búsqueda | Unidades | Evita confundir mermas o devoluciones a proveedor con demanda de clientes. | Sin salidas, muestra `0` (`Demanda: 0 · Otras: 0`). | `310` uds (`Demanda: 285 [Venta 210, Serv. 75] · Otras: 25`). |
| **D3-5** | **Movimiento Neto del Período** | Variación neta de unidades físicas considerando entradas, salidas totales y diferencias con signo de ajustes de conteo. | Determinar si el inventario se está expandiendo (acumulación) o contrayendo (desacumulación). | $\text{Neto} = \text{Entradas} - \text{SalidasTotales} + \sum \text{DiferenciaAjuste}$. | `dbo.MovimientoInventario` (`TipoMovimiento`, `Cantidad`, `Motivo`) | Fechas, Categoría, Estado, Tipo/Subtipo Mov., Búsqueda | Unidades (`+` / `-`) | Un valor positivo alto con baja demanda sugiere sobreacumulación; negativo sostenido alerta descapitalización de stock. | Si no hay ajustes con diferencia explícita en `Motivo`, $\text{DiferenciaAjuste} = 0$. | `+66` uds (`Ajustes netos: -4 uds en 2 conteos`). |
| **D3-6** | **Productos sin Movimiento (Inactividad)** | Productos sin transacciones en el período filtrado, más conteo de activos sin actividad en los últimos 30, 60 y 90 días. | Detectar inventario estancado u obsoleto para promociones o depuración de catálogo. | Productos donde $TotalMovs = 0$ en el rango, y evaluación en ventanas móviles $[Hasta - (N-1), Hasta]$ para $N \in \{30,60,90\}$. | `dbo.Producto`, `dbo.MovimientoInventario` (`IdProducto`, `Fecha`) | Fechas, Categoría, Estado, Umbral Inactividad (`30/60/90d`) | Productos (SKUs) | Permite actuar sobre productos que llevan más de 1, 2 o 3 meses inmovilizados. | Si todo el catálogo tuvo actividad, muestra `0`. | `15` en el período (`Activos sin mov · 30d: 18 | 60d: 14 | 90d: 9`). |
| **D3-7** | **Líderes por Perspectiva Separada** | Identifica separadamente: 1) Producto con mayor salida, 2) Producto con mayor entrada, y 3) Producto con mayor frecuencia de eventos. | Evitar mezclar volumen de unidades con frecuencia de transacciones en un único indicador ambiguo. | $\arg\max(\text{Salidas})$, $\arg\max(\text{Entradas})$ y $\arg\max(\text{TotalMovimientos})$. | `dbo.Producto`, `dbo.MovimientoInventario` | Todos los filtros de Dashboard 3 | Producto + Unidades / Eventos | Identifica el producto estrella en ventas/uso, el más reabastecido y el de mayor tráfico operativo en bodega. | Si no hay actividad en una perspectiva, indica `"Sin salidas/entradas/movimientos en el período"`. | Salida: `Shampoo Hipoalergénico (85 uds / 14 sal.)`. |

---

### 2.2 KPIs del Dashboard 4: `Disponibilidad y Reposición`

| # | Nombre del Indicador | Definición Funcional | Objetivo de Negocio | Fórmula / Lógica de Cálculo | Campos y Tablas (`SIGIPP`) | Filtros Aplicables | Unidad | Interpretación Gerencial | Limitaciones / Caso Borde Sin Datos | Ejemplo Numérico |
| :- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **D4-1** | **Productos sin Existencias (`Stock = 0`)** | Cantidad de productos evaluados cuyo stock disponible actual es menor o igual a cero. | Visibilizar quiebres de stock activos que impiden ventas o servicios inmediatos. | $\text{COUNT}(IdProducto)$ donde $\text{StockDisponible} \le 0$. | `dbo.Producto` (`StockActual`, `Estado`, `IdCategoria`) | Categoría, Estado Disponibilidad, Estado Catálogo, Proveedor, Búsqueda | Productos (SKUs) | Prioridad **P1 (Urgente)**: requieren orden de compra o recepción inmediata. | Si no hay agotados, devuelve `0`. | `2` productos agotados. |
| **D4-2** | **Productos Bajo Stock Mínimo (`1 .. Mínimo`)** | Productos que aún tienen unidades físicas ($\ge 1$), pero se encuentran en o por debajo de su umbral `StockMinimo`. | Activar el reabastecimiento preventivo antes de llegar al quiebre total (`Stock = 0`). | $\text{COUNT}(IdProducto)$ donde $1 \le \text{StockDisponible} \le \text{StockMinimo}$. | `dbo.Producto` (`StockActual`, `StockMinimo`) | Categoría, Estado Disponibilidad, Estado Catálogo, Proveedor, Búsqueda | Productos (SKUs) | Prioridad **P2 (Crítico)** si no tienen orden de compra en tránsito que cubra la brecha. | Mutuamente excluyente con `Sin Existencias` para evitar doble conteo. | `3` productos bajo mínimo. |
| **D4-3** | **Total en Punto de Reposición (`≤ Mínimo`)** | Suma total de productos críticos (`Sin Existencias` + `Bajo Stock Mínimo`). | Conocer la carga total de artículos que han tocado su punto de reorden. | $\text{COUNT}(IdProducto)$ donde $\text{StockDisponible} \le \text{StockMinimo}$. | `dbo.Producto` (`StockActual`, `StockMinimo`) | Todos los filtros de Dashboard 4 | Productos (SKUs) | Concilia exactamente con el criterio de alerta del sistema (`StockActual <= StockMinimo`). | Devuelve `0` cuando todo el catálogo supera el mínimo. | `5` productos (`2` agotados + `3` bajo mínimo). |
| **D4-4** | **% del Catálogo en Riesgo y Alerta de Cobertura** | Proporción de productos evaluados en punto de reposición, complementada con los productos cuya cobertura estimada es $\le 15$ días. | Medir el nivel de vulnerabilidad del catálogo ante la demanda actual. | $\%= (\text{Críticos} / \text{TotalEvaluados}) \times 100$; Cobertura $\le 15\text{d}$ cuando $0 < \text{StockDisponible}/\text{ConsumoDiario} \le 15$. | `dbo.Producto`, `dbo.MovimientoInventario` | Todos los filtros + Horizonte de Consumo (`30/60/90/180d`) | Porcentaje (`%`) y Productos | Permite anticipar quiebres incluso en productos que hoy aparentan estar por encima del mínimo pero se consumen rápido. | Si `TotalEvaluados = 0`, devuelve `0.0%`. | `13,2%` en riesgo (`Cobertura ≤ 15 días: 4 prod.`). |
| **D4-5** | **Stock Disponible Total (`Físico - Reservas`)** | Total de unidades disponibles para venta o servicio, transparentando existencias físicas y reservas. | Informar el volumen físico neto disponible en la Bodega Central de Pink Poodle. | $\text{StockDisponible} = \sum (\text{StockActual} - \text{ReservasVigentes})$, con $\text{ReservasVigentes} = 0$. | `dbo.Producto` (`StockActual`) | Todos los filtros de Dashboard 4 | Unidades | Muestra la capacidad física inmediata de respuesta. | El modelo actual no posee tabla de reservas; se documenta `Reservas: 0`. | `645` uds disponibles (`Físico: 645 · Reservas: 0`). |
| **D4-6** | **Unidades en Tránsito (Órdenes de Compra Abiertas)** | Unidades solicitadas pendientes de recepción en órdenes de compra con estado `Pendiente` o `Parcial`. | Evitar duplicar compras de productos que ya fueron pedidos al proveedor y están en camino. | $\sum (\text{CantidadSolicitada} - \text{CantidadRecibida})$ en `dbo.DetalleOrdenCompra` con `OrdenCompra.Estado IN ('Pendiente','Parcial')`. | `dbo.OrdenCompra`, `dbo.DetalleOrdenCompra` | Todos los filtros de Dashboard 4 | Unidades y N.º de OC | Diferencia entre productos críticos desatendidos (**P2**) y productos críticos ya cubiertos por una OC en curso (**P3**). | Si no hay órdenes abiertas, muestra `0 uds (0 órdenes abiertas)`. | `48` uds en tránsito (`3 órdenes de compra abiertas`). |
| **D4-7** | **Brecha para Alcanzar Stock Mínimo (Bruta, Neta y Costo)** | Unidades faltantes para restituir todos los productos al menos a su `StockMinimo`, descontando el tránsito para obtener la brecha neta y valorizando al costo unitario actual. | Cuantificar cuántas unidades falta pedir y el presupuesto estimado de compra requerido. | $\text{BrechaMin} = \max(0, \text{StockMinimo} - \text{StockDisponible})$; $\text{BrechaNeta} = \max(0, \text{BrechaMin} - \text{EnTránsito})$; $\text{Costo} = \text{BrechaMin} \times \text{CostoUnitario}$. | `dbo.Producto` (`StockActual`, `StockMinimo`, `CostoUnitario`), `dbo.DetalleOrdenCompra` | Todos los filtros de Dashboard 4 | Unidades y Colones (`₡`) | Guía directamente la emisión de órdenes de compra en `/12_Abastecimiento.html`. | Como no existe `StockMaximo`, se etiqueta explícitamente como *Brecha para alcanzar stock mínimo* y se incluye *Sugerencia operativa (mínimo + 1)*. | `34` uds (`Neta tras OC: 18 uds · Costo est.: ₡142 500`). |
| **D4-8** | **Productos Sobre Mínimo con Baja Rotación (`> 90 días`)** | Productos cuyo stock supera el mínimo pero no registran demanda en el horizonte o tienen más de 90 días de cobertura estimada. | Detectar sobreacumulación relativa e inmovilización de capital sin necesidad de inventar un `StockMaximo` inexistente. | $\text{StockDisponible} > \text{StockMinimo}$ y ($\text{ConsumoDiario} == 0$ o $\text{DíasCobertura} > 90$). | `dbo.Producto`, `dbo.MovimientoInventario` | Todos los filtros + Horizonte de Consumo | Productos (SKUs) | Indica en qué artículos **no** se debe concentrar nueva inversión de compras hasta rotar el inventario existente. | Si todos los productos sobre el mínimo rotan en $\le 90$ días, muestra `0`. | `11` productos con baja rotación (`Stock adecuado activo: 22 prod.`). |

---

## 3. IMPLEMENTACIÓN TÉCNICA Y ARCHIVOS MODIFICADOS / CREADOS

### 3.1 Resumen de Archivos Intervenidos
1. **[`Controllers/08_DashboardController.cs`](file:///c:/Users/sebas/Desktop/TEST1_SIGIPP_01_ESTRUCTURA_CORREGIDA/TEST1_SIGIPP_01/Controllers/08_DashboardController.cs)**:
   - Se conservó intacto el método `ObtenerResumen()` (`GET /api/dashboard/resumen`) que alimenta el **Dashboard General**.
   - Se implementó `ObtenerAnalisisProductosMovimientos()` (`GET /api/dashboard/productos-movimientos`) protegido con `[Authorize(Policy = "DashboardConsulta")]` para el **Dashboard 3**.
   - Se implementó `ObtenerDisponibilidadReposicion()` (`GET /api/dashboard/disponibilidad-reposicion`) protegido con `[Authorize(Policy = "DashboardConsulta")]` para el **Dashboard 4**.
2. **[`wwwroot/dashboard_FUNCIONAL.html`](file:///c:/Users/sebas/Desktop/TEST1_SIGIPP_01_ESTRUCTURA_CORREGIDA/TEST1_SIGIPP_01/wwwroot/dashboard_FUNCIONAL.html)**:
   - Se actualizaron los textos e íconos de las pestañas 3 y 4 a **`Análisis de Productos y Movimientos`** (`data-dashboard="3"`) y **`Disponibilidad y Reposición`** (`data-dashboard="4"`).
   - Se conservaron intactos `Dashboard General`, `Análisis Financiero`, `Dashboard 5` y `Dashboard 6`.
   - Se maquetaron las secciones `<section id="panel-3">` y `<section id="panel-4">` siguiendo el sistema de diseño corporativo de Pink Poodle (`#d81b60`, tarjetas `.fin-card` / `.fin-metric`, grillas responsivas y tablas analíticas).
3. **[`wwwroot/dashboard-analitica.js`](file:///c:/Users/sebas/Desktop/TEST1_SIGIPP_01_ESTRUCTURA_CORREGIDA/TEST1_SIGIPP_01/wwwroot/dashboard-analitica.js)**:
   - Módulo JavaScript encapsulado (`window.SIGIPPAnalitica`) que gestiona el estado, peticiones asíncronas con cancelación (`AbortController`), renderizado de los 12 componentes visuales en Chart.js 4.4.0, ordenamiento multicriterio y paginación local de tablas para los Dashboards 3 y 4.

### 3.2 Endpoints Backend Desarrollados
- **`GET /api/dashboard/productos-movimientos`**:
  - **Parámetros Query**: `desde` (`DateOnly`), `hasta` (`DateOnly`), `idCategoria` (`int?`), `estadoProducto` (`byte?`), `tipoMovimiento` (`string?`), `subtipoMovimiento` (`string?`), `diasInactividad` (`int`, default `30`), `busqueda` (`string?`), `idProductoEvolucion` (`int?`).
  - **Respuesta JSON**: `filtrosDisponibles`, `filtroAplicado`, `kpis`, `tendenciaMensual`, `rankings` (`topSalidas`, `topDemanda`, `topEntradas`, `topFrecuencia`), `movimientosPorCategoria`, `distribucionTiposMotivos`, `evolucionProductoSeleccionado`, `resumenAbc`, `tablaProductos`.
- **`GET /api/dashboard/disponibilidad-reposicion`**:
  - **Parámetros Query**: `idCategoria` (`int?`), `estadoDisponibilidad` (`string?`), `estadoProducto` (`byte?`, default `1`), `idProveedor` (`int?`), `diasHorizonteConsumo` (`int`, default `90`), `busqueda` (`string?`).
  - **Respuesta JSON**: `metadatosModelo`, `filtrosDisponibles`, `filtroAplicado`, `kpis`, `distribucionEstados`, `rankingCriticos`, `rankingRiesgoCobertura`, `disponibilidadPorCategoria`, `disponibilidadPorProveedor`, `tendenciaCriticos`, `tablaReposicion`.

---

## 4. GUÍA DE VALIDACIÓN MANUAL EN VISUAL STUDIO 2022

Para verificar el funcionamiento completo sin utilizar consolas externas:

1. **Ejecución en Visual Studio 2022**:
   - Abrir `TEST1_SIGIPP_01/SIGIPP.csproj` en Visual Studio 2022 y presionar **F5** (o el botón **https / IIS Express**).
   - Iniciar sesión en `/login.html` con un usuario con permiso `DashboardConsulta` (por ejemplo, rol **Administrador**).
2. **Verificación de Pestañas Existentes**:
   - Confirmar que **Dashboard General** (`#general`) y **Análisis Financiero** (`#financiero`) cargan exactamente igual que antes, y que **Dashboard 5** y **Dashboard 6** permanecen sin alteraciones.
3. **Verificación de Dashboard 3 (`Análisis de Productos y Movimientos` · `#3`)**:
   - Hacer clic en la pestaña **Análisis de Productos y Movimientos**.
   - Probar los botones rápidos de período (`30d`, `90d`, `6m`, `12m`), el filtro por **Categoría**, **Tipo de movimiento**, **Motivo / Subtipo real** y **Umbral de inactividad** (`30`, `60`, `90` días).
   - Cambiar el selector del gráfico **Top 10 Productos por Actividad** entre *Mayor Salida Total*, *Mayor Demanda Real*, *Mayor Entrada* y *Mayor Frecuencia*.
   - Seleccionar distintos productos en **Trazabilidad de Producto Seleccionado** y verificar el filtro por Clase ABC (`A`, `B`, `C`, `Sin demanda`) y la paginación de la tabla inferior.
4. **Verificación de Dashboard 4 (`Disponibilidad y Reposición` · `#4`)**:
   - Hacer clic en la pestaña **Disponibilidad y Reposición**.
   - Verificar las 8 tarjetas KPI, el banner de alerta de abastecimiento y las notas de transparencia del modelo.
   - Filtrar por **Estado de disponibilidad** (*Críticos*, *Sin existencias*, *Bajo stock mínimo*, *Alerta de cobertura ≤ 15 días*, *Sobre mínimo · Baja rotación*), **Proveedor asociado** y **Horizonte de velocidad de consumo** (`30`, `60`, `90`, `180` días).
   - Comprobar en la **Matriz de Prioridad de Reposición** los niveles `P1` a `P5`, las unidades en tránsito de órdenes de compra abiertas y el enlace directo a `/12_Abastecimiento.html`.
