using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;

namespace SIGIPP.Controllers
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class DashboardController : ControllerBase
    {
        private static readonly Regex DiferenciaAjusteRegex = new(
            @"diferencia\s+([+-]?\d+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled
        );

        private readonly SIGIPPContext _context;

        public DashboardController(SIGIPPContext context)
        {
            _context = context;
        }

        [HttpGet("resumen")]
        [Authorize(Policy = "DashboardConsulta")]
        public async Task<IActionResult> ObtenerResumen()
        {
            var productos = await _context.Productos
                .AsNoTracking()
                .Include(producto => producto.Categoria)
                .ToListAsync();

            var activos = productos.Where(producto => producto.Estado == 1).ToList();
            var alertas = activos
                .Where(producto => producto.StockActual <= producto.StockMinimo)
                .OrderBy(producto => producto.StockActual)
                .Take(4)
                .Select(producto => new
                {
                    producto.IdProducto,
                    producto.SKU,
                    producto.Nombre,
                    producto.StockActual,
                    producto.StockMinimo
                })
                .ToList();

            var inicioMes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var inicioMesSiguiente = inicioMes.AddMonths(1);
            var movimientosMes = await _context.MovimientosInventario
                .AsNoTracking()
                .CountAsync(movimiento =>
                    movimiento.Fecha >= inicioMes &&
                    movimiento.Fecha < inicioMesSiguiente);

            var movimientosRecientes = await _context.MovimientosInventario
                .AsNoTracking()
                .OrderByDescending(movimiento => movimiento.Fecha)
                .Take(5)
                .Select(movimiento => new
                {
                    movimiento.Fecha,
                    Producto = movimiento.Producto == null
                        ? "Producto no disponible"
                        : movimiento.Producto.Nombre,
                    movimiento.TipoMovimiento,
                    movimiento.Cantidad
                })
                .ToListAsync();

            var distribucionCategorias = activos
                .GroupBy(producto => producto.Categoria?.Nombre ?? "Sin categoría")
                .Select(grupo => new
                {
                    Categoria = grupo.Key,
                    Cantidad = grupo.Count()
                })
                .OrderByDescending(grupo => grupo.Cantidad)
                .ToList();

            var nivelesStock = activos
                .OrderBy(producto => producto.StockActual)
                .Take(8)
                .Select(producto => new
                {
                    producto.Nombre,
                    producto.StockActual,
                    producto.StockMinimo
                })
                .ToList();

            return Ok(new
            {
                totalActivos = activos.Count,
                valorInventario = activos.Sum(producto => producto.Precio * producto.StockActual),
                totalAlertas = activos.Count(producto => producto.StockActual <= producto.StockMinimo),
                movimientosMes,
                alertas,
                movimientosRecientes,
                distribucionCategorias,
                nivelesStock
            });
        }

        // =========================================================================
        // DASHBOARD 3: ANÁLISIS DE PRODUCTOS Y MOVIMIENTOS
        // =========================================================================

        private sealed record ClasificacionMovimientoInfo(
            string TipoNormalizado,
            string SubtipoCodigo,
            string SubtipoEtiqueta,
            bool EsVenta,
            bool EsServicio,
            bool EsDemandaReal,
            int DiferenciaConSigno
        );

        private static ClasificacionMovimientoInfo ClasificarMovimiento(
            string? tipoMovimiento,
            int cantidad,
            string? motivoRaw)
        {
            var tipo = (tipoMovimiento ?? string.Empty).Trim();
            var motivo = (motivoRaw ?? string.Empty).Trim();

            if (string.Equals(tipo, "Entrada", StringComparison.OrdinalIgnoreCase))
            {
                var esRecepcionOrden =
                    motivo.Contains("recepción orden", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("recepcion orden", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("orden #", StringComparison.OrdinalIgnoreCase);

                return new ClasificacionMovimientoInfo(
                    TipoNormalizado: "Entrada",
                    SubtipoCodigo: esRecepcionOrden ? "recepcion" : "compra",
                    SubtipoEtiqueta: esRecepcionOrden
                        ? "Entrada · Recepción de Orden de Compra"
                        : "Entrada · Compra a Proveedor",
                    EsVenta: false,
                    EsServicio: false,
                    EsDemandaReal: false,
                    DiferenciaConSigno: Math.Abs(cantidad)
                );
            }

            if (string.Equals(tipo, "Salida", StringComparison.OrdinalIgnoreCase))
            {
                if (motivo.Contains("venta", StringComparison.OrdinalIgnoreCase))
                {
                    return new ClasificacionMovimientoInfo(
                        TipoNormalizado: "Salida",
                        SubtipoCodigo: "venta",
                        SubtipoEtiqueta: "Salida · Venta en Tienda",
                        EsVenta: true,
                        EsServicio: false,
                        EsDemandaReal: true,
                        DiferenciaConSigno: -Math.Abs(cantidad)
                    );
                }

                if (motivo.Contains("servicio", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("estético", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("estetico", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("grooming", StringComparison.OrdinalIgnoreCase))
                {
                    return new ClasificacionMovimientoInfo(
                        TipoNormalizado: "Salida",
                        SubtipoCodigo: "servicio",
                        SubtipoEtiqueta: "Salida · Servicio Estético / Grooming",
                        EsVenta: false,
                        EsServicio: true,
                        EsDemandaReal: true,
                        DiferenciaConSigno: -Math.Abs(cantidad)
                    );
                }

                if (motivo.Contains("merma", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("dañado", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("danado", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("vencid", StringComparison.OrdinalIgnoreCase))
                {
                    return new ClasificacionMovimientoInfo(
                        TipoNormalizado: "Salida",
                        SubtipoCodigo: "merma",
                        SubtipoEtiqueta: "Salida · Merma / Producto Dañado",
                        EsVenta: false,
                        EsServicio: false,
                        EsDemandaReal: false,
                        DiferenciaConSigno: -Math.Abs(cantidad)
                    );
                }

                if (motivo.Contains("devolucion", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("devolución", StringComparison.OrdinalIgnoreCase))
                {
                    return new ClasificacionMovimientoInfo(
                        TipoNormalizado: "Salida",
                        SubtipoCodigo: "devolucion",
                        SubtipoEtiqueta: "Salida · Devolución a Proveedor",
                        EsVenta: false,
                        EsServicio: false,
                        EsDemandaReal: false,
                        DiferenciaConSigno: -Math.Abs(cantidad)
                    );
                }

                if (motivo.Contains("muestra", StringComparison.OrdinalIgnoreCase) ||
                    motivo.Contains("interno", StringComparison.OrdinalIgnoreCase))
                {
                    return new ClasificacionMovimientoInfo(
                        TipoNormalizado: "Salida",
                        SubtipoCodigo: "muestra",
                        SubtipoEtiqueta: "Salida · Muestra / Uso Interno",
                        EsVenta: false,
                        EsServicio: false,
                        EsDemandaReal: false,
                        DiferenciaConSigno: -Math.Abs(cantidad)
                    );
                }

                return new ClasificacionMovimientoInfo(
                    TipoNormalizado: "Salida",
                    SubtipoCodigo: "otra-salida",
                    SubtipoEtiqueta: "Salida · Otros Motivos Operativos",
                    EsVenta: false,
                    EsServicio: false,
                    EsDemandaReal: false,
                    DiferenciaConSigno: -Math.Abs(cantidad)
                );
            }

            var coincidencia = DiferenciaAjusteRegex.Match(motivo);
            var diferenciaAjuste = coincidencia.Success && int.TryParse(coincidencia.Groups[1].Value, out var parsed)
                ? parsed
                : 0;

            return new ClasificacionMovimientoInfo(
                TipoNormalizado: "Ajuste",
                SubtipoCodigo: "ajuste",
                SubtipoEtiqueta: diferenciaAjuste >= 0
                    ? "Ajuste · Conteo Físico (+)"
                    : "Ajuste · Conteo Físico (-)",
                EsVenta: false,
                EsServicio: false,
                EsDemandaReal: false,
                DiferenciaConSigno: diferenciaAjuste
            );
        }

        [HttpGet("productos-movimientos")]
        [Authorize(Policy = "DashboardConsulta")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> ObtenerAnalisisProductosMovimientos(
            [FromQuery] DateOnly? desde,
            [FromQuery] DateOnly? hasta,
            [FromQuery] int? idCategoria,
            [FromQuery] byte? estadoProducto,
            [FromQuery] string? tipoMovimiento,
            [FromQuery] string? subtipoMovimiento,
            [FromQuery] int diasInactividad = 30,
            [FromQuery] string? busqueda = null,
            [FromQuery] int? idProductoEvolucion = null,
            CancellationToken cancellationToken = default)
        {
            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var fechaHasta = hasta ?? hoy;
            var fechaDesdePorDefecto = new DateOnly(fechaHasta.Year, fechaHasta.Month, 1).AddMonths(-5);
            var fechaDesde = desde ?? fechaDesdePorDefecto;

            if (fechaDesde > fechaHasta)
            {
                return BadRequest(new
                {
                    message = "La fecha inicial no puede ser posterior a la fecha final."
                });
            }

            if (fechaHasta > hoy)
            {
                return BadRequest(new
                {
                    message = "La fecha final no puede ser futura."
                });
            }

            if (estadoProducto.HasValue && estadoProducto.Value is not (0 or 1))
            {
                return BadRequest(new
                {
                    message = "El filtro de estado del producto no es válido."
                });
            }

            diasInactividad = diasInactividad is 30 or 60 or 90
                ? diasInactividad
                : Math.Clamp(diasInactividad, 7, 365);

            var inicio = fechaDesde.ToDateTime(TimeOnly.MinValue);
            var finExclusivo = fechaHasta.AddDays(1).ToDateTime(TimeOnly.MinValue);
            var diasPeriodo = Math.Max(1, fechaHasta.DayNumber - fechaDesde.DayNumber + 1);

            var categorias = await _context.Categorias
                .AsNoTracking()
                .Where(c => c.Estado == 1)
                .OrderBy(c => c.Nombre)
                .Select(c => new
                {
                    c.IdCategoria,
                    c.Nombre
                })
                .ToListAsync(cancellationToken);

            var textoBusqueda = string.IsNullOrWhiteSpace(busqueda)
                ? null
                : busqueda.Trim();

            var productosQuery = _context.Productos
                .AsNoTracking()
                .AsQueryable();

            if (idCategoria.HasValue && idCategoria.Value > 0)
            {
                productosQuery = productosQuery.Where(p => p.IdCategoria == idCategoria.Value);
            }

            if (estadoProducto.HasValue)
            {
                productosQuery = productosQuery.Where(p => p.Estado == estadoProducto.Value);
            }

            if (textoBusqueda != null)
            {
                productosQuery = productosQuery.Where(p =>
                    p.Nombre.Contains(textoBusqueda) ||
                    p.SKU.Contains(textoBusqueda));
            }

            var productos = await productosQuery
                .OrderBy(p => p.Nombre)
                .Select(p => new
                {
                    p.IdProducto,
                    p.SKU,
                    p.Nombre,
                    p.IdCategoria,
                    Categoria = p.Categoria != null ? p.Categoria.Nombre : "Sin categoría",
                    p.StockActual,
                    p.StockMinimo,
                    p.Estado
                })
                .ToListAsync(cancellationToken);

            var idsProductos = productos.Select(p => p.IdProducto).ToHashSet();

            var movimientosRaw = idsProductos.Count == 0
                ? []
                : await _context.MovimientosInventario
                    .AsNoTracking()
                    .Where(m => idsProductos.Contains(m.IdProducto) && m.Fecha < finExclusivo)
                    .OrderBy(m => m.Fecha)
                    .ThenBy(m => m.IdMovimiento)
                    .Select(m => new
                    {
                        m.IdMovimiento,
                        m.IdProducto,
                        m.IdProveedor,
                        m.TipoMovimiento,
                        m.Cantidad,
                        m.StockResultante,
                        m.Motivo,
                        m.Fecha
                    })
                    .ToListAsync(cancellationToken);

            var tipoFiltro = string.IsNullOrWhiteSpace(tipoMovimiento) ||
                             string.Equals(tipoMovimiento, "todos", StringComparison.OrdinalIgnoreCase)
                ? null
                : tipoMovimiento.Trim();

            var subtipoFiltro = string.IsNullOrWhiteSpace(subtipoMovimiento) ||
                                string.Equals(subtipoMovimiento, "todos", StringComparison.OrdinalIgnoreCase)
                ? null
                : subtipoMovimiento.Trim().ToLowerInvariant();

            var movimientosClasificados = movimientosRaw
                .Select(m =>
                {
                    var info = ClasificarMovimiento(m.TipoMovimiento, m.Cantidad, m.Motivo);
                    return new
                    {
                        m.IdMovimiento,
                        m.IdProducto,
                        m.IdProveedor,
                        m.Fecha,
                        m.Cantidad,
                        m.StockResultante,
                        Motivo = m.Motivo ?? string.Empty,
                        info.TipoNormalizado,
                        info.SubtipoCodigo,
                        info.SubtipoEtiqueta,
                        info.EsVenta,
                        info.EsServicio,
                        info.EsDemandaReal,
                        info.DiferenciaConSigno
                    };
                })
                .ToList();

            var ultimoMovimientoPorProducto = movimientosClasificados
                .GroupBy(m => m.IdProducto)
                .ToDictionary(
                    g => g.Key,
                    g => g.Max(x => x.Fecha)
                );

            var movimientosPeriodo = movimientosClasificados
                .Where(m => m.Fecha >= inicio && m.Fecha < finExclusivo)
                .Where(m => tipoFiltro == null || string.Equals(m.TipoNormalizado, tipoFiltro, StringComparison.OrdinalIgnoreCase))
                .Where(m => subtipoFiltro == null || string.Equals(m.SubtipoCodigo, subtipoFiltro, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var fechaCorteHasta = fechaHasta.ToDateTime(TimeOnly.MaxValue);
            var productosActivosLista = productos.Where(p => p.Estado == 1).ToList();

            int ContarSinMovimientoEnVentana(int dias)
            {
                var limite = fechaHasta.AddDays(-(dias - 1)).ToDateTime(TimeOnly.MinValue);
                var conActividadReciente = movimientosClasificados
                    .Where(m => m.Fecha >= limite && m.Fecha <= fechaCorteHasta)
                    .Select(m => m.IdProducto)
                    .ToHashSet();

                return productosActivosLista.Count(p => !conActividadReciente.Contains(p.IdProducto));
            }

            var sinMov30 = ContarSinMovimientoEnVentana(30);
            var sinMov60 = ContarSinMovimientoEnVentana(60);
            var sinMov90 = ContarSinMovimientoEnVentana(90);
            var sinMovUmbral = ContarSinMovimientoEnVentana(diasInactividad);

            var movsPorProducto = movimientosPeriodo
                .GroupBy(m => m.IdProducto)
                .ToDictionary(g => g.Key, g => g.ToList());

            var totalDemandaGlobal = movimientosPeriodo
                .Where(m => m.TipoNormalizado == "Salida" && m.EsDemandaReal)
                .Sum(m => m.Cantidad);

            var metricasProductosPreliminar = productos
                .Select(p =>
                {
                    movsPorProducto.TryGetValue(p.IdProducto, out var lista);
                    lista ??= [];

                    var entradas = lista.Where(m => m.TipoNormalizado == "Entrada").ToList();
                    var salidas = lista.Where(m => m.TipoNormalizado == "Salida").ToList();
                    var ajustes = lista.Where(m => m.TipoNormalizado == "Ajuste").ToList();

                    var entradasUnidades = entradas.Sum(m => m.Cantidad);
                    var salidasTotalesUnidades = salidas.Sum(m => m.Cantidad);
                    var salidasVentaUnidades = salidas.Where(m => m.EsVenta).Sum(m => m.Cantidad);
                    var salidasServicioUnidades = salidas.Where(m => m.EsServicio).Sum(m => m.Cantidad);
                    var salidasDemandaUnidades = salidasVentaUnidades + salidasServicioUnidades;
                    var salidasOtrasUnidades = salidasTotalesUnidades - salidasDemandaUnidades;
                    var ajustesNetoUnidades = ajustes.Sum(m => m.DiferenciaConSigno);
                    var ajustesAbsolutoUnidades = ajustes.Sum(m => Math.Abs(m.DiferenciaConSigno != 0 ? m.DiferenciaConSigno : m.Cantidad));
                    var movimientoNeto = entradasUnidades - salidasTotalesUnidades + ajustesNetoUnidades;

                    ultimoMovimientoPorProducto.TryGetValue(p.IdProducto, out var ultimaFecha);
                    var tieneUltimo = ultimoMovimientoPorProducto.ContainsKey(p.IdProducto);
                    int? diasSinMov = tieneUltimo
                        ? Math.Max(0, fechaHasta.DayNumber - DateOnly.FromDateTime(ultimaFecha).DayNumber)
                        : null;

                    double? diasPromedioEntreMovs = null;
                    if (lista.Count >= 2)
                    {
                        var fechasOrdenadas = lista.Select(m => m.Fecha).OrderBy(f => f).ToList();
                        var sumaIntervalos = 0d;
                        for (var i = 1; i < fechasOrdenadas.Count; i++)
                        {
                            sumaIntervalos += (fechasOrdenadas[i] - fechasOrdenadas[i - 1]).TotalDays;
                        }
                        diasPromedioEntreMovs = Math.Round(sumaIntervalos / (fechasOrdenadas.Count - 1), 1);
                    }

                    var velocidadSalidaDiaria = Math.Round(salidasDemandaUnidades / (double)diasPeriodo, 2);

                    var stockFinal = lista.Count > 0 ? lista[^1].StockResultante : p.StockActual;
                    var stockInicial = lista.Count > 0
                        ? Math.Max(0, lista[0].StockResultante - lista[0].DiferenciaConSigno)
                        : p.StockActual;
                    var stockPromedio = (stockInicial + stockFinal) / 2.0;
                    double? rotacionOperativa = stockPromedio > 0
                        ? Math.Round(salidasDemandaUnidades / stockPromedio, 2)
                        : null;

                    return new
                    {
                        p.IdProducto,
                        p.SKU,
                        p.Nombre,
                        p.IdCategoria,
                        p.Categoria,
                        p.Estado,
                        p.StockActual,
                        p.StockMinimo,
                        entradasUnidades,
                        entradasTransacciones = entradas.Count,
                        salidasTotalesUnidades,
                        salidasTotalesTransacciones = salidas.Count,
                        salidasVentaUnidades,
                        salidasServicioUnidades,
                        salidasDemandaUnidades,
                        salidasOtrasUnidades,
                        ajustesTransacciones = ajustes.Count,
                        ajustesNetoUnidades,
                        ajustesAbsolutoUnidades,
                        movimientoNeto,
                        totalMovimientos = lista.Count,
                        ultimoMovimientoFecha = tieneUltimo ? (DateTime?)ultimaFecha : null,
                        diasSinMovimiento = diasSinMov,
                        diasPromedioEntreMovimientos = diasPromedioEntreMovs,
                        velocidadSalidaDiaria,
                        rotacionOperativa
                    };
                })
                .ToList();

            var ordenAbc = metricasProductosPreliminar
                .OrderByDescending(x => x.salidasDemandaUnidades)
                .ThenByDescending(x => x.salidasTotalesUnidades)
                .ThenBy(x => x.Nombre)
                .ToList();

            var claseAbcPorProducto = new Dictionary<int, (string Clase, double ParticipacionPct, double AcumuladoPct)>();
            var acumuladoDemanda = 0d;

            foreach (var item in ordenAbc)
            {
                if (item.salidasDemandaUnidades <= 0 || totalDemandaGlobal <= 0)
                {
                    claseAbcPorProducto[item.IdProducto] = ("Sin demanda", 0d, Math.Round(acumuladoDemanda, 1));
                    continue;
                }

                var pct = (item.salidasDemandaUnidades * 100.0) / totalDemandaGlobal;
                var previo = acumuladoDemanda;
                acumuladoDemanda += pct;

                var clase = previo < 80.0
                    ? "A"
                    : previo < 95.0
                        ? "B"
                        : "C";

                claseAbcPorProducto[item.IdProducto] = (
                    clase,
                    Math.Round(pct, 2),
                    Math.Round(Math.Min(100.0, acumuladoDemanda), 1)
                );
            }

            var tablaProductos = metricasProductosPreliminar
                .Select(item =>
                {
                    var abc = claseAbcPorProducto[item.IdProducto];
                    string estadoActividad;
                    if (item.totalMovimientos == 0)
                    {
                        estadoActividad = "Sin actividad";
                    }
                    else if ((item.diasSinMovimiento.HasValue && item.diasSinMovimiento.Value >= diasInactividad) ||
                             (item.salidasTotalesUnidades <= 1 && item.totalMovimientos <= 1))
                    {
                        estadoActividad = "Movimiento lento";
                    }
                    else if (abc.Clase == "A" || item.totalMovimientos >= 5 || item.salidasDemandaUnidades >= 10)
                    {
                        estadoActividad = "Alta actividad";
                    }
                    else
                    {
                        estadoActividad = "Actividad regular";
                    }

                    return new
                    {
                        item.IdProducto,
                        sku = item.SKU,
                        nombre = item.Nombre,
                        idCategoria = item.IdCategoria,
                        categoria = item.Categoria,
                        estadoCatalogo = item.Estado == 1 ? "Activo" : "Inactivo",
                        estadoCodigo = item.Estado,
                        stockActual = item.StockActual,
                        stockMinimo = item.StockMinimo,
                        item.entradasUnidades,
                        item.entradasTransacciones,
                        item.salidasTotalesUnidades,
                        item.salidasTotalesTransacciones,
                        item.salidasVentaUnidades,
                        item.salidasServicioUnidades,
                        item.salidasDemandaUnidades,
                        item.salidasOtrasUnidades,
                        item.ajustesTransacciones,
                        item.ajustesNetoUnidades,
                        item.ajustesAbsolutoUnidades,
                        item.movimientoNeto,
                        item.totalMovimientos,
                        item.ultimoMovimientoFecha,
                        item.diasSinMovimiento,
                        item.diasPromedioEntreMovimientos,
                        item.velocidadSalidaDiaria,
                        item.rotacionOperativa,
                        claseAbc = abc.Clase,
                        participacionDemandaPct = abc.ParticipacionPct,
                        acumuladoDemandaPct = abc.AcumuladoPct,
                        estadoActividad
                    };
                })
                .OrderByDescending(x => x.salidasTotalesUnidades)
                .ThenByDescending(x => x.totalMovimientos)
                .ThenBy(x => x.nombre)
                .ToList();

            var productosConMovCount = tablaProductos.Count(x => x.totalMovimientos > 0);
            var productosSinMovCount = tablaProductos.Count - productosConMovCount;

            var entradasTotales = movimientosPeriodo
                .Where(m => m.TipoNormalizado == "Entrada")
                .Sum(m => m.Cantidad);
            var transaccionesEntrada = movimientosPeriodo
                .Count(m => m.TipoNormalizado == "Entrada");

            var salidasTotales = movimientosPeriodo
                .Where(m => m.TipoNormalizado == "Salida")
                .Sum(m => m.Cantidad);
            var transaccionesSalida = movimientosPeriodo
                .Count(m => m.TipoNormalizado == "Salida");

            var salidasVenta = movimientosPeriodo
                .Where(m => m.TipoNormalizado == "Salida" && m.EsVenta)
                .Sum(m => m.Cantidad);
            var salidasServicio = movimientosPeriodo
                .Where(m => m.TipoNormalizado == "Salida" && m.EsServicio)
                .Sum(m => m.Cantidad);
            var salidasOtras = salidasTotales - (salidasVenta + salidasServicio);

            var ajustesNetos = movimientosPeriodo
                .Where(m => m.TipoNormalizado == "Ajuste")
                .Sum(m => m.DiferenciaConSigno);
            var transaccionesAjuste = movimientosPeriodo
                .Count(m => m.TipoNormalizado == "Ajuste");

            var liderSalida = tablaProductos
                .Where(x => x.salidasTotalesUnidades > 0)
                .OrderByDescending(x => x.salidasTotalesUnidades)
                .ThenByDescending(x => x.salidasTotalesTransacciones)
                .Select(x => new
                {
                    x.IdProducto,
                    x.sku,
                    x.nombre,
                    x.categoria,
                    unidades = x.salidasTotalesUnidades,
                    transacciones = x.salidasTotalesTransacciones
                })
                .FirstOrDefault();

            var liderEntrada = tablaProductos
                .Where(x => x.entradasUnidades > 0)
                .OrderByDescending(x => x.entradasUnidades)
                .ThenByDescending(x => x.entradasTransacciones)
                .Select(x => new
                {
                    x.IdProducto,
                    x.sku,
                    x.nombre,
                    x.categoria,
                    unidades = x.entradasUnidades,
                    transacciones = x.entradasTransacciones
                })
                .FirstOrDefault();

            var liderFrecuencia = tablaProductos
                .Where(x => x.totalMovimientos > 0)
                .OrderByDescending(x => x.totalMovimientos)
                .ThenByDescending(x => x.salidasTotalesUnidades + x.entradasUnidades)
                .Select(x => new
                {
                    x.IdProducto,
                    x.sku,
                    x.nombre,
                    x.categoria,
                    transacciones = x.totalMovimientos,
                    unidadesTotales = x.entradasUnidades + x.salidasTotalesUnidades + x.ajustesAbsolutoUnidades
                })
                .FirstOrDefault();

            var meses = new List<(int Year, int Month, string Clave, string Etiqueta)>();
            var cursorMes = new DateOnly(fechaDesde.Year, fechaDesde.Month, 1);
            var finMes = new DateOnly(fechaHasta.Year, fechaHasta.Month, 1);
            var cultura = System.Globalization.CultureInfo.GetCultureInfo("es-CR");

            while (cursorMes <= finMes)
            {
                var clave = $"{cursorMes.Year:D4}-{cursorMes.Month:D2}";
                var fechaTmp = cursorMes.ToDateTime(TimeOnly.MinValue);
                var etiqueta = fechaTmp.ToString("MMM yyyy", cultura);
                meses.Add((cursorMes.Year, cursorMes.Month, clave, etiqueta));
                cursorMes = cursorMes.AddMonths(1);
            }

            var tendenciaMensual = meses
                .Select(m =>
                {
                    var delMes = movimientosPeriodo
                        .Where(ev => ev.Fecha.Year == m.Year && ev.Fecha.Month == m.Month)
                        .ToList();

                    var ent = delMes.Where(ev => ev.TipoNormalizado == "Entrada").Sum(ev => ev.Cantidad);
                    var salTotal = delMes.Where(ev => ev.TipoNormalizado == "Salida").Sum(ev => ev.Cantidad);
                    var salDemanda = delMes.Where(ev => ev.TipoNormalizado == "Salida" && ev.EsDemandaReal).Sum(ev => ev.Cantidad);
                    var salOtras = salTotal - salDemanda;
                    var ajuNeto = delMes.Where(ev => ev.TipoNormalizado == "Ajuste").Sum(ev => ev.DiferenciaConSigno);

                    return new
                    {
                        periodo = m.Clave,
                        etiqueta = m.Etiqueta,
                        entradas = ent,
                        salidasTotales = salTotal,
                        salidasDemanda = salDemanda,
                        salidasOtras = salOtras,
                        ajustesNetos = ajuNeto,
                        movimientoNeto = ent - salTotal + ajuNeto,
                        transacciones = delMes.Count
                    };
                })
                .ToList();

            var totalEventosPeriodo = Math.Max(1, movimientosPeriodo.Count);
            var totalUnidadesMovidas = Math.Max(
                1,
                tablaProductos.Sum(x => x.entradasUnidades + x.salidasTotalesUnidades + x.ajustesAbsolutoUnidades)
            );

            var movimientosPorCategoria = tablaProductos
                .GroupBy(x => new { x.idCategoria, x.categoria })
                .Select(g =>
                {
                    var ent = g.Sum(x => x.entradasUnidades);
                    var salTotal = g.Sum(x => x.salidasTotalesUnidades);
                    var salVenta = g.Sum(x => x.salidasVentaUnidades);
                    var salServ = g.Sum(x => x.salidasServicioUnidades);
                    var salOtras = g.Sum(x => x.salidasOtrasUnidades);
                    var ajuNeto = g.Sum(x => x.ajustesNetoUnidades);
                    var ajuAbs = g.Sum(x => x.ajustesAbsolutoUnidades);
                    var movs = g.Sum(x => x.totalMovimientos);
                    var volumenTotal = ent + salTotal + ajuAbs;

                    return new
                    {
                        idCategoria = g.Key.idCategoria,
                        categoria = g.Key.categoria,
                        totalProductos = g.Count(),
                        productosConMovimiento = g.Count(x => x.totalMovimientos > 0),
                        productosSinMovimiento = g.Count(x => x.totalMovimientos == 0),
                        entradasUnidades = ent,
                        salidasTotalesUnidades = salTotal,
                        salidasVentaUnidades = salVenta,
                        salidasServicioUnidades = salServ,
                        salidasOtrasUnidades = salOtras,
                        ajustesNetoUnidades = ajuNeto,
                        totalTransacciones = movs,
                        volumenUnidadesMovidas = volumenTotal,
                        concentracionTransaccionesPct = Math.Round((movs * 100.0) / totalEventosPeriodo, 1),
                        concentracionUnidadesPct = Math.Round((volumenTotal * 100.0) / totalUnidadesMovidas, 1)
                    };
                })
                .OrderByDescending(x => x.volumenUnidadesMovidas)
                .ThenBy(x => x.categoria)
                .ToList();

            var totalUnidadesClasificadas = Math.Max(
                1,
                movimientosPeriodo.Sum(m => Math.Abs(m.DiferenciaConSigno != 0 ? m.DiferenciaConSigno : m.Cantidad))
            );

            var distribucionTiposMotivos = movimientosPeriodo
                .GroupBy(m => new { m.TipoNormalizado, m.SubtipoCodigo, m.SubtipoEtiqueta })
                .Select(g =>
                {
                    var uds = g.Sum(m => Math.Abs(m.DiferenciaConSigno != 0 ? m.DiferenciaConSigno : m.Cantidad));
                    var txs = g.Count();
                    return new
                    {
                        tipo = g.Key.TipoNormalizado,
                        subtipoCodigo = g.Key.SubtipoCodigo,
                        etiqueta = g.Key.SubtipoEtiqueta,
                        transacciones = txs,
                        unidades = uds,
                        porcentajeTransacciones = Math.Round((txs * 100.0) / totalEventosPeriodo, 1),
                        porcentajeUnidades = Math.Round((uds * 100.0) / totalUnidadesClasificadas, 1)
                    };
                })
                .OrderByDescending(x => x.unidades)
                .ThenByDescending(x => x.transacciones)
                .ToList();

            var idProdSeleccionado = idProductoEvolucion.HasValue && idsProductos.Contains(idProductoEvolucion.Value)
                ? idProductoEvolucion.Value
                : liderSalida?.IdProducto
                  ?? liderFrecuencia?.IdProducto
                  ?? productos.FirstOrDefault()?.IdProducto;

            var prodSeleccionadoInfo = productos.FirstOrDefault(p => p.IdProducto == idProdSeleccionado);
            var evolucionProducto = meses
                .Select(m =>
                {
                    var finDeMes = new DateOnly(m.Year, m.Month, DateTime.DaysInMonth(m.Year, m.Month));
                    if (finDeMes > fechaHasta) finDeMes = fechaHasta;
                    var corteMesExclusivo = finDeMes.AddDays(1).ToDateTime(TimeOnly.MinValue);

                    var delMes = idProdSeleccionado.HasValue
                        ? movimientosClasificados
                            .Where(ev =>
                                ev.IdProducto == idProdSeleccionado.Value &&
                                ev.Fecha >= inicio &&
                                ev.Fecha < finExclusivo &&
                                ev.Fecha.Year == m.Year &&
                                ev.Fecha.Month == m.Month)
                            .ToList()
                        : [];

                    var ultimoHastaMes = idProdSeleccionado.HasValue
                        ? movimientosClasificados
                            .Where(ev => ev.IdProducto == idProdSeleccionado.Value && ev.Fecha < corteMesExclusivo)
                            .OrderByDescending(ev => ev.Fecha)
                            .ThenByDescending(ev => ev.IdMovimiento)
                            .FirstOrDefault()
                        : null;

                    return new
                    {
                        periodo = m.Clave,
                        etiqueta = m.Etiqueta,
                        entradas = delMes.Where(ev => ev.TipoNormalizado == "Entrada").Sum(ev => ev.Cantidad),
                        salidasDemanda = delMes.Where(ev => ev.TipoNormalizado == "Salida" && ev.EsDemandaReal).Sum(ev => ev.Cantidad),
                        salidasOtras = delMes.Where(ev => ev.TipoNormalizado == "Salida" && !ev.EsDemandaReal).Sum(ev => ev.Cantidad),
                        salidasTotales = delMes.Where(ev => ev.TipoNormalizado == "Salida").Sum(ev => ev.Cantidad),
                        stockCierre = ultimoHastaMes?.StockResultante ?? prodSeleccionadoInfo?.StockActual ?? 0
                    };
                })
                .ToList();

            var resumenAbc = new[] { "A", "B", "C", "Sin demanda" }
                .Select(clase =>
                {
                    var grupo = tablaProductos.Where(p => p.claseAbc == clase).ToList();
                    return new
                    {
                        clase,
                        cantidadProductos = grupo.Count,
                        unidadesDemanda = grupo.Sum(p => p.salidasDemandaUnidades),
                        unidadesSalidaTotal = grupo.Sum(p => p.salidasTotalesUnidades),
                        stockActualTotal = grupo.Sum(p => p.stockActual)
                    };
                })
                .ToList();

            return Ok(new
            {
                filtrosDisponibles = new
                {
                    categorias,
                    productosSelector = productos.Select(p => new
                    {
                        p.IdProducto,
                        p.SKU,
                        p.Nombre,
                        p.IdCategoria,
                        p.Categoria,
                        p.Estado
                    })
                },
                filtroAplicado = new
                {
                    desde = fechaDesde.ToString("yyyy-MM-dd"),
                    hasta = fechaHasta.ToString("yyyy-MM-dd"),
                    diasPeriodo,
                    idCategoria,
                    estadoProducto,
                    tipoMovimiento = tipoFiltro ?? "todos",
                    subtipoMovimiento = subtipoFiltro ?? "todos",
                    diasInactividad,
                    busqueda = textoBusqueda ?? string.Empty,
                    idProductoEvolucion = idProdSeleccionado
                },
                kpis = new
                {
                    totalProductosCatalogo = productos.Count,
                    productosActivos = productos.Count(p => p.Estado == 1),
                    productosInactivos = productos.Count(p => p.Estado == 0),
                    productosConMovimiento = productosConMovCount,
                    porcentajeConMovimiento = productos.Count > 0
                        ? Math.Round((productosConMovCount * 100.0) / productos.Count, 1)
                        : 0.0,
                    productosSinMovimientoPeriodo = productosSinMovCount,
                    productosSinMovimientoUmbral = sinMovUmbral,
                    productosSinMovimiento30d = sinMov30,
                    productosSinMovimiento60d = sinMov60,
                    productosSinMovimiento90d = sinMov90,
                    unidadesEntrada = entradasTotales,
                    transaccionesEntrada,
                    unidadesSalidaTotal = salidasTotales,
                    transaccionesSalida,
                    unidadesSalidaVenta = salidasVenta,
                    unidadesSalidaServicio = salidasServicio,
                    unidadesSalidaDemandaReal = salidasVenta + salidasServicio,
                    unidadesSalidaOtras = salidasOtras,
                    unidadesAjusteNeto = ajustesNetos,
                    transaccionesAjuste,
                    movimientoNeto = entradasTotales - salidasTotales + ajustesNetos,
                    totalTransacciones = movimientosPeriodo.Count,
                    liderSalida,
                    liderEntrada,
                    liderFrecuencia
                },
                tendenciaMensual,
                rankings = new
                {
                    topSalidas = tablaProductos
                        .Where(x => x.salidasTotalesUnidades > 0)
                        .OrderByDescending(x => x.salidasTotalesUnidades)
                        .ThenByDescending(x => x.salidasDemandaUnidades)
                        .Take(10)
                        .ToList(),
                    topDemanda = tablaProductos
                        .Where(x => x.salidasDemandaUnidades > 0)
                        .OrderByDescending(x => x.salidasDemandaUnidades)
                        .ThenByDescending(x => x.salidasTotalesUnidades)
                        .Take(10)
                        .ToList(),
                    topEntradas = tablaProductos
                        .Where(x => x.entradasUnidades > 0)
                        .OrderByDescending(x => x.entradasUnidades)
                        .ThenByDescending(x => x.entradasTransacciones)
                        .Take(10)
                        .ToList(),
                    topFrecuencia = tablaProductos
                        .Where(x => x.totalMovimientos > 0)
                        .OrderByDescending(x => x.totalMovimientos)
                        .ThenByDescending(x => x.salidasTotalesUnidades + x.entradasUnidades)
                        .Take(10)
                        .ToList()
                },
                movimientosPorCategoria,
                distribucionTiposMotivos,
                evolucionProductoSeleccionado = new
                {
                    idProducto = prodSeleccionadoInfo?.IdProducto,
                    sku = prodSeleccionadoInfo?.SKU ?? string.Empty,
                    nombre = prodSeleccionadoInfo?.Nombre ?? "Sin producto seleccionado",
                    categoria = prodSeleccionadoInfo?.Categoria ?? string.Empty,
                    series = evolucionProducto
                },
                resumenAbc,
                tablaProductos
            });
        }

        // =========================================================================
        // DASHBOARD 4: DISPONIBILIDAD, ABASTECIMIENTO Y RIESGO DE INVENTARIO
        // =========================================================================

        [HttpGet("disponibilidad-reposicion")]
        [Authorize(Policy = "DashboardConsulta")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> ObtenerDisponibilidadReposicion(
            [FromQuery] int? idCategoria,
            [FromQuery] string? estadoDisponibilidad,
            [FromQuery] byte? estadoProducto = 1,
            [FromQuery] int? idProveedor = null,
            [FromQuery] int diasHorizonteConsumo = 90,
            [FromQuery] string? busqueda = null,
            CancellationToken cancellationToken = default)
        {
            if (estadoProducto.HasValue && estadoProducto.Value is not (0 or 1))
            {
                return BadRequest(new
                {
                    message = "El filtro de estado del producto no es válido."
                });
            }

            diasHorizonteConsumo = diasHorizonteConsumo is 30 or 60 or 90 or 180
                ? diasHorizonteConsumo
                : Math.Clamp(diasHorizonteConsumo, 15, 365);

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var inicioHorizonte = hoy.AddDays(-(diasHorizonteConsumo - 1)).ToDateTime(TimeOnly.MinValue);
            var finHoyExclusivo = hoy.AddDays(1).ToDateTime(TimeOnly.MinValue);

            var categorias = await _context.Categorias
                .AsNoTracking()
                .Where(c => c.Estado == 1)
                .OrderBy(c => c.Nombre)
                .Select(c => new
                {
                    c.IdCategoria,
                    c.Nombre
                })
                .ToListAsync(cancellationToken);

            var proveedores = await _context.Proveedores
                .AsNoTracking()
                .Where(p => p.Estado == 1)
                .OrderBy(p => p.Nombre)
                .Select(p => new
                {
                    p.IdProveedor,
                    p.Nombre
                })
                .ToListAsync(cancellationToken);

            var textoBusqueda = string.IsNullOrWhiteSpace(busqueda)
                ? null
                : busqueda.Trim();

            var productosQuery = _context.Productos
                .AsNoTracking()
                .AsQueryable();

            if (idCategoria.HasValue && idCategoria.Value > 0)
            {
                productosQuery = productosQuery.Where(p => p.IdCategoria == idCategoria.Value);
            }

            if (estadoProducto.HasValue)
            {
                productosQuery = productosQuery.Where(p => p.Estado == estadoProducto.Value);
            }

            if (textoBusqueda != null)
            {
                productosQuery = productosQuery.Where(p =>
                    p.Nombre.Contains(textoBusqueda) ||
                    p.SKU.Contains(textoBusqueda));
            }

            var productosBase = await productosQuery
                .OrderBy(p => p.Nombre)
                .Select(p => new
                {
                    p.IdProducto,
                    p.SKU,
                    p.Nombre,
                    p.IdCategoria,
                    Categoria = p.Categoria != null ? p.Categoria.Nombre : "Sin categoría",
                    p.Precio,
                    p.CostoUnitario,
                    p.StockActual,
                    p.StockMinimo,
                    p.Estado
                })
                .ToListAsync(cancellationToken);

            var idsProductosBase = productosBase.Select(p => p.IdProducto).ToHashSet();

            var lineasOrdenAbiertas = idsProductosBase.Count == 0
                ? []
                : await _context.DetallesOrdenCompra
                    .AsNoTracking()
                    .Where(d =>
                        idsProductosBase.Contains(d.IdProducto) &&
                        d.OrdenCompra != null &&
                        (d.OrdenCompra.Estado == "Pendiente" || d.OrdenCompra.Estado == "Parcial") &&
                        d.CantidadSolicitada > d.CantidadRecibida)
                    .Select(d => new
                    {
                        d.IdProducto,
                        d.IdOrdenCompra,
                        IdProveedor = d.OrdenCompra!.IdProveedor,
                        Proveedor = d.OrdenCompra.Proveedor != null ? d.OrdenCompra.Proveedor.Nombre : "Proveedor",
                        Pendiente = d.CantidadSolicitada - d.CantidadRecibida,
                        d.OrdenCompra.FechaCreacion
                    })
                    .ToListAsync(cancellationToken);

            var transitoPorProducto = lineasOrdenAbiertas
                .GroupBy(x => x.IdProducto)
                .ToDictionary(
                    g => g.Key,
                    g => new
                    {
                        UnidadesEnTransito = g.Sum(x => x.Pendiente),
                        OrdenesCount = g.Select(x => x.IdOrdenCompra).Distinct().Count(),
                        UltimoProveedorId = g.OrderByDescending(x => x.FechaCreacion).First().IdProveedor,
                        UltimoProveedorNombre = g.OrderByDescending(x => x.FechaCreacion).First().Proveedor
                    }
                );

            var movimientosHistoricos = idsProductosBase.Count == 0
                ? []
                : await _context.MovimientosInventario
                    .AsNoTracking()
                    .Where(m => idsProductosBase.Contains(m.IdProducto) && m.Fecha < finHoyExclusivo)
                    .OrderBy(m => m.Fecha)
                    .ThenBy(m => m.IdMovimiento)
                    .Select(m => new
                    {
                        m.IdMovimiento,
                        m.IdProducto,
                        m.IdProveedor,
                        ProveedorNombre = m.Proveedor != null ? m.Proveedor.Nombre : null,
                        m.TipoMovimiento,
                        m.Cantidad,
                        m.StockResultante,
                        m.Motivo,
                        m.Fecha
                    })
                    .ToListAsync(cancellationToken);

            var ultimoProveedorEntradaPorProducto = movimientosHistoricos
                .Where(m => m.IdProveedor.HasValue && !string.IsNullOrWhiteSpace(m.ProveedorNombre))
                .GroupBy(m => m.IdProducto)
                .ToDictionary(
                    g => g.Key,
                    g =>
                    {
                        var ult = g.OrderByDescending(x => x.Fecha).ThenByDescending(x => x.IdMovimiento).First();
                        return (IdProveedor: ult.IdProveedor!.Value, Nombre: ult.ProveedorNombre!);
                    }
                );

            var salidasHorizontePorProducto = movimientosHistoricos
                .Where(m => m.Fecha >= inicioHorizonte && m.Fecha < finHoyExclusivo && m.TipoMovimiento == "Salida")
                .Select(m =>
                {
                    var info = ClasificarMovimiento(m.TipoMovimiento, m.Cantidad, m.Motivo);
                    return new
                    {
                        m.IdProducto,
                        m.Cantidad,
                        m.Fecha,
                        info.EsDemandaReal,
                        info.EsVenta,
                        info.EsServicio
                    };
                })
                .GroupBy(m => m.IdProducto)
                .ToDictionary(g => g.Key, g => g.ToList());

            var itemsEvaluados = productosBase
                .Select(p =>
                {
                    transitoPorProducto.TryGetValue(p.IdProducto, out var transito);
                    var unidadesEnTransito = transito?.UnidadesEnTransito ?? 0;
                    var ordenesAbiertas = transito?.OrdenesCount ?? 0;

                    int? idProvAsociado = transito?.UltimoProveedorId;
                    string proveedorAsociado = transito?.UltimoProveedorNombre ?? "Sin proveedor registrado";

                    if (!idProvAsociado.HasValue && ultimoProveedorEntradaPorProducto.TryGetValue(p.IdProducto, out var provEnt))
                    {
                        idProvAsociado = provEnt.IdProveedor;
                        proveedorAsociado = provEnt.Nombre;
                    }

                    salidasHorizontePorProducto.TryGetValue(p.IdProducto, out var salidasProd);
                    salidasProd ??= [];

                    var consumoDemandaUnidades = salidasProd.Where(s => s.EsDemandaReal).Sum(s => s.Cantidad);
                    var salidasVentaUnidades = salidasProd.Where(s => s.EsVenta).Sum(s => s.Cantidad);
                    var salidasServicioUnidades = salidasProd.Where(s => s.EsServicio).Sum(s => s.Cantidad);
                    var salidasOtrasUnidades = salidasProd.Where(s => !s.EsDemandaReal).Sum(s => s.Cantidad);
                    var diasConConsumo = salidasProd.Where(s => s.EsDemandaReal).Select(s => s.Fecha.Date).Distinct().Count();

                    var stockFisico = p.StockActual;
                    var reservasVigentes = 0;
                    var stockDisponible = stockFisico - reservasVigentes;

                    var consumoPromedioDiario = Math.Round(consumoDemandaUnidades / (double)diasHorizonteConsumo, 3);
                    double? diasCobertura = stockDisponible <= 0
                        ? 0.0
                        : consumoPromedioDiario > 0
                            ? Math.Round(stockDisponible / consumoPromedioDiario, 1)
                            : null;

                    string estadoDispCodigo;
                    string estadoDispEtiqueta;
                    if (stockDisponible <= 0)
                    {
                        estadoDispCodigo = "sin-stock";
                        estadoDispEtiqueta = "Sin existencias";
                    }
                    else if (stockDisponible <= p.StockMinimo)
                    {
                        estadoDispCodigo = "bajo-minimo";
                        estadoDispEtiqueta = "Bajo stock mínimo";
                    }
                    else if (consumoPromedioDiario <= 0 || (diasCobertura.HasValue && diasCobertura.Value > 90.0))
                    {
                        estadoDispCodigo = "baja-rotacion";
                        estadoDispEtiqueta = "Sobre mínimo · Baja rotación (>90d)";
                    }
                    else
                    {
                        estadoDispCodigo = "adecuado";
                        estadoDispEtiqueta = "Stock adecuado";
                    }

                    var diferenciaContraMinimo = stockDisponible - p.StockMinimo;
                    var brechaAlcanzarMinimo = Math.Max(0, p.StockMinimo - stockDisponible);
                    var cantidadSugeridaOperativa = stockDisponible <= p.StockMinimo
                        ? Math.Max(1, (p.StockMinimo + 1) - stockDisponible)
                        : 0;
                    var brechaNetaTrasTransito = Math.Max(0, brechaAlcanzarMinimo - unidadesEnTransito);
                    var sugeridaNetaTrasTransito = Math.Max(0, cantidadSugeridaOperativa - unidadesEnTransito);

                    string nivelRiesgoCobertura;
                    if (stockDisponible <= 0)
                        nivelRiesgoCobertura = "Agotado (0 días)";
                    else if (diasCobertura.HasValue && diasCobertura.Value <= 7.0)
                        nivelRiesgoCobertura = "Riesgo inminente (≤ 7 días)";
                    else if (diasCobertura.HasValue && diasCobertura.Value <= 15.0)
                        nivelRiesgoCobertura = "Alerta temprana (8 a 15 días)";
                    else if (diasCobertura.HasValue && diasCobertura.Value <= 30.0)
                        nivelRiesgoCobertura = "Cobertura media (16 a 30 días)";
                    else if (diasCobertura.HasValue)
                        nivelRiesgoCobertura = "Cobertura holgada (> 30 días)";
                    else
                        nivelRiesgoCobertura = "Sin demanda en el período";

                    int prioridadOrden;
                    string prioridadCodigo;
                    string prioridadEtiqueta;
                    string justificacionPrioridad;

                    if (stockDisponible <= 0)
                    {
                        prioridadOrden = 1;
                        prioridadCodigo = "P1";
                        prioridadEtiqueta = "P1 · Urgente (Sin stock)";
                        justificacionPrioridad = consumoDemandaUnidades > 0
                            ? $"Agotado con demanda histórica activa ({consumoDemandaUnidades} uds en {diasHorizonteConsumo}d)."
                            : "Existencia en cero; requiere reposición para restituir disponibilidad en catálogo.";
                    }
                    else if (stockDisponible <= p.StockMinimo && brechaNetaTrasTransito > 0)
                    {
                        prioridadOrden = 2;
                        prioridadCodigo = "P2";
                        prioridadEtiqueta = "P2 · Crítico (Bajo mínimo)";
                        justificacionPrioridad = $"Stock ({stockDisponible}) en o bajo el mínimo ({p.StockMinimo}); faltan {brechaAlcanzarMinimo} uds para el mínimo.";
                    }
                    else if (stockDisponible <= p.StockMinimo && brechaNetaTrasTransito == 0 && unidadesEnTransito > 0)
                    {
                        prioridadOrden = 3;
                        prioridadCodigo = "P3";
                        prioridadEtiqueta = "P3 · En Tránsito (OC abierta)";
                        justificacionPrioridad = $"Bajo mínimo hoy ({stockDisponible}/{p.StockMinimo}), pero cubierto con {unidadesEnTransito} uds en orden de compra abierta.";
                    }
                    else if (diasCobertura.HasValue && diasCobertura.Value <= 15.0)
                    {
                        prioridadOrden = 3;
                        prioridadCodigo = "P3";
                        prioridadEtiqueta = "P3 · Preventivo (Cobertura ≤ 15d)";
                        justificacionPrioridad = $"Sobre el mínimo hoy, pero su velocidad de consumo ({consumoPromedioDiario:F2} uds/día) agotaría el stock en ~{diasCobertura.Value:F1} días.";
                    }
                    else if (diasCobertura.HasValue && diasCobertura.Value <= 30.0)
                    {
                        prioridadOrden = 4;
                        prioridadCodigo = "P4";
                        prioridadEtiqueta = "P4 · Seguimiento (Cobertura 16-30d)";
                        justificacionPrioridad = $"Disponibilidad estable con cobertura estimada de {diasCobertura.Value:F1} días.";
                    }
                    else
                    {
                        prioridadOrden = 5;
                        prioridadCodigo = "P5";
                        prioridadEtiqueta = "P5 · Abastecido";
                        justificacionPrioridad = estadoDispCodigo == "baja-rotacion"
                            ? "Stock por encima del mínimo sin salidas recientes o con cobertura mayor a 90 días."
                            : "Nivel de stock saludable respecto al mínimo y al ritmo de consumo.";
                    }

                    var ratioFaltante = p.StockMinimo > 0
                        ? Math.Clamp((double)(p.StockMinimo - stockDisponible) / p.StockMinimo, -1.0, 1.0)
                        : (stockDisponible <= 0 ? 1.0 : 0.0);
                    var puntajeCriticidad = Math.Round(
                        (6 - prioridadOrden) * 18.0 +
                        (ratioFaltante * 10.0) +
                        Math.Min(12.0, consumoPromedioDiario * 10.0),
                        1
                    );

                    return new
                    {
                        p.IdProducto,
                        sku = p.SKU,
                        nombre = p.Nombre,
                        idCategoria = p.IdCategoria,
                        categoria = p.Categoria,
                        estadoCatalogo = p.Estado == 1 ? "Activo" : "Inactivo",
                        estadoCodigo = p.Estado,
                        precioVenta = p.Precio,
                        costoUnitario = p.CostoUnitario,
                        stockFisico,
                        reservasVigentes,
                        stockDisponible,
                        stockMinimo = p.StockMinimo,
                        diferenciaContraMinimo,
                        brechaAlcanzarMinimo,
                        cantidadSugeridaOperativa,
                        unidadesEnTransito,
                        ordenesAbiertas,
                        brechaNetaTrasTransito,
                        sugeridaNetaTrasTransito,
                        costoEstimadoBrechaMinimo = Math.Round(brechaAlcanzarMinimo * p.CostoUnitario, 2),
                        costoEstimadoSugeridaOperativa = Math.Round(cantidadSugeridaOperativa * p.CostoUnitario, 2),
                        consumoDemandaUnidades,
                        salidasVentaUnidades,
                        salidasServicioUnidades,
                        salidasOtrasUnidades,
                        diasConConsumo,
                        consumoPromedioDiario,
                        diasCobertura,
                        nivelRiesgoCobertura,
                        estadoDisponibilidadCodigo = estadoDispCodigo,
                        estadoDisponibilidadEtiqueta = estadoDispEtiqueta,
                        prioridadOrden,
                        prioridadCodigo,
                        prioridadEtiqueta,
                        justificacionPrioridad,
                        puntajeCriticidad,
                        idProveedorAsociado = idProvAsociado,
                        proveedorAsociado
                    };
                })
                .ToList();

            var itemsFiltrados = itemsEvaluados
                .Where(x => !idProveedor.HasValue || idProveedor.Value <= 0 || x.idProveedorAsociado == idProveedor.Value)
                .Where(x =>
                {
                    if (string.IsNullOrWhiteSpace(estadoDisponibilidad) ||
                        string.Equals(estadoDisponibilidad, "todos", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    var filtro = estadoDisponibilidad.Trim().ToLowerInvariant();
                    return filtro switch
                    {
                        "criticos" => x.stockDisponible <= x.stockMinimo,
                        "riesgo-cobertura" => x.diasCobertura.HasValue && x.diasCobertura.Value <= 15.0,
                        _ => string.Equals(x.estadoDisponibilidadCodigo, filtro, StringComparison.OrdinalIgnoreCase)
                    };
                })
                .OrderBy(x => x.prioridadOrden)
                .ThenByDescending(x => x.puntajeCriticidad)
                .ThenBy(x => x.stockDisponible)
                .ThenBy(x => x.nombre)
                .ToList();

            var totalEvaluados = itemsFiltrados.Count;
            var sinExistenciasCount = itemsFiltrados.Count(x => x.estadoDisponibilidadCodigo == "sin-stock");
            var bajoMinimoEstrictoCount = itemsFiltrados.Count(x => x.estadoDisponibilidadCodigo == "bajo-minimo");
            var totalBajoOEnMinimo = itemsFiltrados.Count(x => x.stockDisponible <= x.stockMinimo);
            var stockAdecuadoCount = itemsFiltrados.Count(x => x.estadoDisponibilidadCodigo == "adecuado");
            var bajaRotacionCount = itemsFiltrados.Count(x => x.estadoDisponibilidadCodigo == "baja-rotacion");
            var riesgoCobertura15dCount = itemsFiltrados.Count(x => x.diasCobertura.HasValue && x.diasCobertura.Value > 0 && x.diasCobertura.Value <= 15.0);

            var distribucionEstados = new[]
            {
                new
                {
                    codigo = "sin-stock",
                    estado = "Sin existencias (Stock = 0)",
                    cantidad = sinExistenciasCount,
                    porcentaje = totalEvaluados > 0 ? Math.Round((sinExistenciasCount * 100.0) / totalEvaluados, 1) : 0.0
                },
                new
                {
                    codigo = "bajo-minimo",
                    estado = "Bajo stock mínimo (1 a Mínimo)",
                    cantidad = bajoMinimoEstrictoCount,
                    porcentaje = totalEvaluados > 0 ? Math.Round((bajoMinimoEstrictoCount * 100.0) / totalEvaluados, 1) : 0.0
                },
                new
                {
                    codigo = "adecuado",
                    estado = "Stock adecuado (Rotación activa)",
                    cantidad = stockAdecuadoCount,
                    porcentaje = totalEvaluados > 0 ? Math.Round((stockAdecuadoCount * 100.0) / totalEvaluados, 1) : 0.0
                },
                new
                {
                    codigo = "baja-rotacion",
                    estado = "Sobre mínimo · Baja rotación (>90d / sin salidas)",
                    cantidad = bajaRotacionCount,
                    porcentaje = totalEvaluados > 0 ? Math.Round((bajaRotacionCount * 100.0) / totalEvaluados, 1) : 0.0
                }
            };

            var rankingCriticos = itemsFiltrados
                .Where(x => x.stockDisponible <= x.stockMinimo || (x.diasCobertura.HasValue && x.diasCobertura.Value <= 15.0))
                .OrderBy(x => x.diferenciaContraMinimo)
                .ThenBy(x => x.stockDisponible)
                .ThenByDescending(x => x.consumoPromedioDiario)
                .Take(12)
                .ToList();

            var rankingRiesgoCobertura = itemsFiltrados
                .Where(x => x.consumoPromedioDiario > 0 || x.stockDisponible <= 0)
                .OrderBy(x => x.diasCobertura ?? 9999.0)
                .ThenByDescending(x => x.consumoPromedioDiario)
                .Take(12)
                .ToList();

            var disponibilidadPorCategoria = itemsFiltrados
                .GroupBy(x => new { x.idCategoria, x.categoria })
                .Select(g => new
                {
                    idCategoria = g.Key.idCategoria,
                    categoria = g.Key.categoria,
                    totalProductos = g.Count(),
                    sinExistencias = g.Count(x => x.estadoDisponibilidadCodigo == "sin-stock"),
                    bajoMinimo = g.Count(x => x.estadoDisponibilidadCodigo == "bajo-minimo"),
                    stockAdecuado = g.Count(x => x.estadoDisponibilidadCodigo == "adecuado"),
                    bajaRotacion = g.Count(x => x.estadoDisponibilidadCodigo == "baja-rotacion"),
                    stockDisponibleTotal = g.Sum(x => x.stockDisponible),
                    stockMinimoTotal = g.Sum(x => x.stockMinimo),
                    brechaAlcanzarMinimoTotal = g.Sum(x => x.brechaAlcanzarMinimo),
                    unidadesEnTransitoTotal = g.Sum(x => x.unidadesEnTransito)
                })
                .OrderByDescending(x => x.sinExistencias + x.bajoMinimo)
                .ThenByDescending(x => x.brechaAlcanzarMinimoTotal)
                .ToList();

            var disponibilidadPorProveedor = itemsFiltrados
                .GroupBy(x => x.proveedorAsociado)
                .Select(g => new
                {
                    proveedor = g.Key,
                    productosAsociados = g.Count(),
                    productosCriticos = g.Count(x => x.stockDisponible <= x.stockMinimo),
                    stockDisponibleTotal = g.Sum(x => x.stockDisponible),
                    brechaAlcanzarMinimoTotal = g.Sum(x => x.brechaAlcanzarMinimo),
                    unidadesEnTransitoTotal = g.Sum(x => x.unidadesEnTransito),
                    costoEstimadoReposicion = Math.Round(g.Sum(x => x.costoEstimadoBrechaMinimo), 2)
                })
                .OrderByDescending(x => x.productosCriticos)
                .ThenByDescending(x => x.brechaAlcanzarMinimoTotal)
                .ToList();

            var cultura = System.Globalization.CultureInfo.GetCultureInfo("es-CR");
            var cortesMensuales = new List<(string Clave, string Etiqueta, DateTime CorteExclusivo, bool EsActual)>();
            var mesBase = new DateOnly(hoy.Year, hoy.Month, 1);

            for (var i = 5; i >= 0; i--)
            {
                var m = mesBase.AddMonths(-i);
                var ultimoDia = i == 0
                    ? hoy
                    : new DateOnly(m.Year, m.Month, DateTime.DaysInMonth(m.Year, m.Month));
                var clave = $"{m.Year:D4}-{m.Month:D2}";
                var etiqueta = m.ToDateTime(TimeOnly.MinValue).ToString("MMM yyyy", cultura);
                cortesMensuales.Add((clave, etiqueta, ultimoDia.AddDays(1).ToDateTime(TimeOnly.MinValue), i == 0));
            }

            var idsFiltradosSet = itemsFiltrados.Select(x => x.IdProducto).ToHashSet();
            var movsDeProductosFiltrados = movimientosHistoricos
                .Where(m => idsFiltradosSet.Contains(m.IdProducto))
                .ToList();

            var tendenciaCriticos = cortesMensuales
                .Select(corte =>
                {
                    var sinStockEnCorte = 0;
                    var bajoMinEnCorte = 0;

                    foreach (var prod in itemsFiltrados)
                    {
                        var ultimoMov = movsDeProductosFiltrados
                            .Where(m => m.IdProducto == prod.IdProducto && m.Fecha < corte.CorteExclusivo)
                            .OrderByDescending(m => m.Fecha)
                            .ThenByDescending(m => m.IdMovimiento)
                            .FirstOrDefault();

                        if (ultimoMov == null && !corte.EsActual)
                        {
                            continue;
                        }

                        var saldoEnCorte = ultimoMov?.StockResultante ?? prod.stockDisponible;
                        if (saldoEnCorte <= 0)
                        {
                            sinStockEnCorte++;
                        }
                        else if (saldoEnCorte <= prod.stockMinimo)
                        {
                            bajoMinEnCorte++;
                        }
                    }

                    return new
                    {
                        periodo = corte.Clave,
                        etiqueta = corte.Etiqueta,
                        sinExistencias = sinStockEnCorte,
                        bajoStockMinimo = bajoMinEnCorte,
                        totalCriticos = sinStockEnCorte + bajoMinEnCorte
                    };
                })
                .ToList();

            return Ok(new
            {
                metadatosModelo = new
                {
                    formulaStockDisponible = "Stock Disponible = StockActual (Existencia Física) - ReservasVigentes (0)",
                    reservasImplementadasEnBd = false,
                    notaReservas = "El esquema de datos actual de SIGIPP no registra reservas de clientes; StockActual representa existencias físicas netas disponibles.",
                    multiBodegaImplementadaEnBd = false,
                    bodegaUnicaNombre = "Bodega Central · Pink Poodle Boutique",
                    notaBodegas = "SIGIPP opera sobre una bodega central única; el desglose operativo se presenta por Categoría y por Proveedor con órdenes de compra en tránsito.",
                    stockMaximoImplementadoEnBd = false,
                    notaStockMaximo = "El catálogo define StockMinimo por producto sin columna StockMaximo; se evalúa sobrecarga mediante cobertura > 90 días o inactividad de salidas."
                },
                filtrosDisponibles = new
                {
                    categorias,
                    proveedores
                },
                filtroAplicado = new
                {
                    idCategoria,
                    estadoDisponibilidad = estadoDisponibilidad ?? "todos",
                    estadoProducto,
                    idProveedor,
                    diasHorizonteConsumo,
                    desdeHorizonte = DateOnly.FromDateTime(inicioHorizonte).ToString("yyyy-MM-dd"),
                    hastaHorizonte = hoy.ToString("yyyy-MM-dd"),
                    busqueda = textoBusqueda ?? string.Empty
                },
                kpis = new
                {
                    totalProductosEvaluados = totalEvaluados,
                    productosSinExistencias = sinExistenciasCount,
                    productosBajoMinimoEstricto = bajoMinimoEstrictoCount,
                    productosCriticosTotales = totalBajoOEnMinimo,
                    porcentajeEnRiesgo = totalEvaluados > 0
                        ? Math.Round((totalBajoOEnMinimo * 100.0) / totalEvaluados, 1)
                        : 0.0,
                    productosRiesgoCobertura15d = riesgoCobertura15dCount,
                    stockFisicoTotal = itemsFiltrados.Sum(x => x.stockFisico),
                    cantidadTotalReservada = 0,
                    stockDisponibleTotal = itemsFiltrados.Sum(x => x.stockDisponible),
                    unidadesEnTransitoTotal = itemsFiltrados.Sum(x => x.unidadesEnTransito),
                    ordenesCompraAbiertasCount = lineasOrdenAbiertas
                        .Where(l => idsFiltradosSet.Contains(l.IdProducto))
                        .Select(l => l.IdOrdenCompra)
                        .Distinct()
                        .Count(),
                    brechaAlcanzarMinimoTotal = itemsFiltrados.Sum(x => x.brechaAlcanzarMinimo),
                    brechaNetaTrasTransitoTotal = itemsFiltrados.Sum(x => x.brechaNetaTrasTransito),
                    cantidadSugeridaOperativaTotal = itemsFiltrados.Sum(x => x.cantidadSugeridaOperativa),
                    costoEstimadoBrechaMinimoTotal = Math.Round(itemsFiltrados.Sum(x => x.costoEstimadoBrechaMinimo), 2),
                    productosBajaRotacionAltaCobertura = bajaRotacionCount,
                    productosStockAdecuado = stockAdecuadoCount
                },
                distribucionEstados,
                rankingCriticos,
                rankingRiesgoCobertura,
                disponibilidadPorCategoria,
                disponibilidadPorProveedor,
                tendenciaCriticos,
                tablaReposicion = itemsFiltrados
            });
        }

        // =========================================================================
        // UTILIDADES COMPARTIDAS POR LOS DASHBOARDS 5 Y 6
        // =========================================================================

        private const int MaxDiasRangoReportes = 1100;

        private static readonly string[] FiltrosTipoReporteValidos =
        {
            "entradas-salidas", "entrada", "salida", "ajuste", "todos"
        };

        /// <summary>
        /// Valida un rango de fechas. Devuelve null si es correcto o el mensaje de error.
        /// Si no se envían fechas, usa los últimos <paramref name="diasPorDefecto"/> días hasta hoy.
        /// </summary>
        private static string? ValidarRangoFechas(
            DateOnly? desde,
            DateOnly? hasta,
            int diasPorDefecto,
            out DateOnly fechaDesde,
            out DateOnly fechaHasta)
        {
            var hoy = DateOnly.FromDateTime(DateTime.Today);
            fechaHasta = hasta ?? hoy;
            fechaDesde = desde ?? fechaHasta.AddDays(-(diasPorDefecto - 1));

            if (fechaDesde > fechaHasta)
            {
                return "La fecha inicial no puede ser posterior a la fecha final.";
            }

            if (fechaHasta > hoy)
            {
                return "La fecha final no puede ser futura.";
            }

            if (fechaHasta.DayNumber - fechaDesde.DayNumber + 1 > MaxDiasRangoReportes)
            {
                return "El rango máximo de consulta es de 36 meses.";
            }

            return null;
        }

        // =========================================================================
        // DASHBOARD 5: ROTACIÓN Y CONSUMO (HU-06)
        // =========================================================================

        [HttpGet("rotacion-consumo")]
        [Authorize(Policy = "DashboardConsulta")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> ObtenerRotacionConsumo(
            [FromQuery] DateOnly? desde,
            [FromQuery] DateOnly? hasta,
            [FromQuery] int? idCategoria,
            CancellationToken cancellationToken = default)
        {
            var errorRango = ValidarRangoFechas(desde, hasta, 180, out var fechaDesde, out var fechaHasta);
            if (errorRango != null)
            {
                return BadRequest(new { message = errorRango });
            }

            var inicio = fechaDesde.ToDateTime(TimeOnly.MinValue);
            var finExclusivo = fechaHasta.AddDays(1).ToDateTime(TimeOnly.MinValue);
            var diasPeriodo = Math.Max(1, fechaHasta.DayNumber - fechaDesde.DayNumber + 1);

            var categorias = await _context.Categorias
                .AsNoTracking()
                .Where(c => c.Estado == 1)
                .OrderBy(c => c.Nombre)
                .Select(c => new
                {
                    c.IdCategoria,
                    c.Nombre
                })
                .ToListAsync(cancellationToken);

            var productosQuery = _context.Productos
                .AsNoTracking()
                .Where(p => p.Estado == 1);

            if (idCategoria.HasValue && idCategoria.Value > 0)
            {
                productosQuery = productosQuery.Where(p => p.IdCategoria == idCategoria.Value);
            }

            var productos = await productosQuery
                .OrderBy(p => p.Nombre)
                .Select(p => new
                {
                    p.IdProducto,
                    p.SKU,
                    p.Nombre,
                    Categoria = p.Categoria != null ? p.Categoria.Nombre : "Sin categoría",
                    p.Precio,
                    p.StockActual,
                    p.StockMinimo
                })
                .ToListAsync(cancellationToken);

            var idsProductos = productos.Select(p => p.IdProducto).ToList();

            var movimientosRaw = idsProductos.Count == 0
                ? []
                : await _context.MovimientosInventario
                    .AsNoTracking()
                    .Where(m =>
                        idsProductos.Contains(m.IdProducto) &&
                        m.Fecha >= inicio &&
                        m.Fecha < finExclusivo)
                    .Select(m => new
                    {
                        m.IdProducto,
                        m.TipoMovimiento,
                        m.Cantidad,
                        m.Motivo,
                        m.Fecha
                    })
                    .ToListAsync(cancellationToken);

            var movimientos = movimientosRaw
                .Select(m =>
                {
                    var info = ClasificarMovimiento(m.TipoMovimiento, m.Cantidad, m.Motivo);
                    return new
                    {
                        m.IdProducto,
                        m.Fecha,
                        Cantidad = Math.Abs(m.Cantidad),
                        info.TipoNormalizado,
                        info.EsDemandaReal
                    };
                })
                .ToList();

            var agregadosPorProducto = movimientos
                .GroupBy(m => m.IdProducto)
                .ToDictionary(
                    g => g.Key,
                    g => new
                    {
                        Entradas = g.Where(m => m.TipoNormalizado == "Entrada").Sum(m => m.Cantidad),
                        Salidas = g.Where(m => m.TipoNormalizado == "Salida").Sum(m => m.Cantidad),
                        Demanda = g.Where(m => m.TipoNormalizado == "Salida" && m.EsDemandaReal).Sum(m => m.Cantidad),
                        Eventos = g.Count()
                    });

            var metricas = productos
                .Select(p =>
                {
                    agregadosPorProducto.TryGetValue(p.IdProducto, out var agg);
                    var entradas = agg?.Entradas ?? 0;
                    var salidas = agg?.Salidas ?? 0;
                    var demanda = agg?.Demanda ?? 0;

                    return new
                    {
                        idProducto = p.IdProducto,
                        sku = p.SKU,
                        nombre = p.Nombre,
                        categoria = p.Categoria,
                        precio = p.Precio,
                        stockActual = p.StockActual,
                        stockMinimo = p.StockMinimo,
                        entradasUnidades = entradas,
                        salidasUnidades = salidas,
                        demandaUnidades = demanda,
                        unidadesMovidas = entradas + salidas,
                        velocidadDiaria = Math.Round(demanda / (double)diasPeriodo, 2),
                        eventos = agg?.Eventos ?? 0
                    };
                })
                .ToList();

            // Alertas de stock mínimo (primer vistazo): sin stock primero, luego menor existencia.
            var alertasCompletas = metricas
                .Where(x => x.stockActual <= x.stockMinimo)
                .OrderBy(x => x.stockActual)
                .ThenBy(x => x.nombre)
                .ToList();

            var alertas = alertasCompletas
                .Take(20)
                .Select(x => new
                {
                    x.idProducto,
                    x.sku,
                    x.nombre,
                    x.categoria,
                    x.stockActual,
                    x.stockMinimo,
                    faltante = Math.Max(0, x.stockMinimo - x.stockActual),
                    estadoCodigo = x.stockActual <= 0 ? "sin-stock" : "bajo-minimo",
                    estado = x.stockActual <= 0 ? "Sin stock" : "Bajo mínimo"
                })
                .ToList();

            var topRotacion = metricas
                .Where(x => x.demandaUnidades > 0)
                .OrderByDescending(x => x.demandaUnidades)
                .ThenByDescending(x => x.salidasUnidades)
                .ThenBy(x => x.nombre)
                .Take(5)
                .ToList();

            var menorMovimiento = metricas
                .Where(x => x.eventos > 0)
                .OrderBy(x => x.unidadesMovidas)
                .ThenBy(x => x.demandaUnidades)
                .ThenBy(x => x.nombre)
                .Take(5)
                .ToList();

            var idsSinMovimiento = metricas
                .Where(x => x.eventos == 0)
                .Select(x => x.idProducto)
                .ToList();

            var ultimosMovimientos = idsSinMovimiento.Count == 0
                ? new Dictionary<int, DateTime>()
                : await _context.MovimientosInventario
                    .AsNoTracking()
                    .Where(m => idsSinMovimiento.Contains(m.IdProducto))
                    .GroupBy(m => m.IdProducto)
                    .Select(g => new
                    {
                        IdProducto = g.Key,
                        Ultima = g.Max(m => m.Fecha)
                    })
                    .ToDictionaryAsync(x => x.IdProducto, x => x.Ultima, cancellationToken);

            var sinMovimientoCompleto = metricas
                .Where(x => x.eventos == 0)
                .Select(x =>
                {
                    DateTime? ultimo = ultimosMovimientos.TryGetValue(x.idProducto, out var fecha)
                        ? fecha
                        : null;

                    return new
                    {
                        x.idProducto,
                        x.sku,
                        x.nombre,
                        x.categoria,
                        x.stockActual,
                        ultimoMovimiento = ultimo,
                        diasSinMovimiento = ultimo.HasValue
                            ? (int?)Math.Max(0, fechaHasta.DayNumber - DateOnly.FromDateTime(ultimo.Value).DayNumber)
                            : null
                    };
                })
                .OrderBy(x => x.ultimoMovimiento ?? DateTime.MinValue)
                .ThenBy(x => x.nombre)
                .ToList();

            var cultura = System.Globalization.CultureInfo.GetCultureInfo("es-CR");
            var mesesRango = new List<(int Year, int Month, string Clave, string Etiqueta)>();
            var cursorMes = new DateOnly(fechaDesde.Year, fechaDesde.Month, 1);
            var ultimoMes = new DateOnly(fechaHasta.Year, fechaHasta.Month, 1);

            while (cursorMes <= ultimoMes)
            {
                mesesRango.Add((
                    cursorMes.Year,
                    cursorMes.Month,
                    $"{cursorMes.Year:D4}-{cursorMes.Month:D2}",
                    cursorMes.ToDateTime(TimeOnly.MinValue).ToString("MMM yyyy", cultura)));
                cursorMes = cursorMes.AddMonths(1);
            }

            var consumoMensual = mesesRango
                .Select(m =>
                {
                    var delMes = movimientos
                        .Where(ev => ev.Fecha.Year == m.Year && ev.Fecha.Month == m.Month)
                        .ToList();

                    return new
                    {
                        periodo = m.Clave,
                        etiqueta = m.Etiqueta,
                        entradas = delMes.Where(ev => ev.TipoNormalizado == "Entrada").Sum(ev => ev.Cantidad),
                        salidas = delMes.Where(ev => ev.TipoNormalizado == "Salida").Sum(ev => ev.Cantidad),
                        salidasDemanda = delMes
                            .Where(ev => ev.TipoNormalizado == "Salida" && ev.EsDemandaReal)
                            .Sum(ev => ev.Cantidad)
                    };
                })
                .ToList();

            var unidadesDemanda = metricas.Sum(x => x.demandaUnidades);

            return Ok(new
            {
                filtrosDisponibles = new { categorias },
                filtroAplicado = new
                {
                    desde = fechaDesde.ToString("yyyy-MM-dd"),
                    hasta = fechaHasta.ToString("yyyy-MM-dd"),
                    diasPeriodo,
                    idCategoria
                },
                kpis = new
                {
                    valorInventario = productos.Sum(p => p.Precio * p.StockActual),
                    productosActivos = productos.Count,
                    alertasStockMinimo = alertasCompletas.Count,
                    productosSinStock = alertasCompletas.Count(x => x.stockActual <= 0),
                    unidadesEntrada = metricas.Sum(x => x.entradasUnidades),
                    unidadesSalida = metricas.Sum(x => x.salidasUnidades),
                    unidadesConsumo = unidadesDemanda,
                    consumoPromedioDiario = Math.Round(unidadesDemanda / (double)diasPeriodo, 2),
                    productosConMovimiento = metricas.Count(x => x.eventos > 0),
                    productosSinMovimiento = sinMovimientoCompleto.Count
                },
                alertas,
                topRotacion,
                menorMovimiento,
                consumoMensual,
                sinMovimientoTotal = sinMovimientoCompleto.Count,
                sinMovimiento = sinMovimientoCompleto.Take(10).ToList()
            });
        }

        // =========================================================================
        // DASHBOARD 6: REPORTES HISTÓRICOS DE MOVIMIENTOS (HU-07)
        // =========================================================================

        private sealed record FilaReporteHistorico(
            int IdMovimiento,
            DateTime Fecha,
            string Producto,
            string Sku,
            string Tipo,
            int Cantidad,
            int StockResultante,
            string Motivo,
            string Responsable
        );

        private static bool CoincideConTipoReporte(string tipoNormalizado, string filtro)
        {
            return filtro switch
            {
                "todos" => true,
                "entrada" => tipoNormalizado == "Entrada",
                "salida" => tipoNormalizado == "Salida",
                "ajuste" => tipoNormalizado == "Ajuste",
                _ => tipoNormalizado is "Entrada" or "Salida"
            };
        }

        private async Task<List<FilaReporteHistorico>> ConsultarReporteHistoricoAsync(
            DateOnly fechaDesde,
            DateOnly fechaHasta,
            string filtroTipo,
            CancellationToken cancellationToken)
        {
            var inicio = fechaDesde.ToDateTime(TimeOnly.MinValue);
            var finExclusivo = fechaHasta.AddDays(1).ToDateTime(TimeOnly.MinValue);

            var crudos = await _context.MovimientosInventario
                .AsNoTracking()
                .Where(m => m.Fecha >= inicio && m.Fecha < finExclusivo)
                .OrderByDescending(m => m.Fecha)
                .ThenByDescending(m => m.IdMovimiento)
                .Select(m => new
                {
                    m.IdMovimiento,
                    m.Fecha,
                    Producto = m.Producto != null ? m.Producto.Nombre : "Producto no disponible",
                    Sku = m.Producto != null ? m.Producto.SKU : string.Empty,
                    m.TipoMovimiento,
                    m.Cantidad,
                    m.StockResultante,
                    m.Motivo,
                    Responsable = m.Usuario != null ? m.Usuario.Nombre : "Usuario no disponible"
                })
                .ToListAsync(cancellationToken);

            return crudos
                .Select(m =>
                {
                    var info = ClasificarMovimiento(m.TipoMovimiento, m.Cantidad, m.Motivo);
                    return new FilaReporteHistorico(
                        m.IdMovimiento,
                        m.Fecha,
                        m.Producto,
                        m.Sku,
                        info.TipoNormalizado,
                        info.DiferenciaConSigno,
                        m.StockResultante,
                        m.Motivo ?? string.Empty,
                        m.Responsable);
                })
                .Where(f => CoincideConTipoReporte(f.Tipo, filtroTipo))
                .ToList();
        }

        private static string NormalizarFiltroTipoReporte(string? tipoMovimiento)
        {
            return string.IsNullOrWhiteSpace(tipoMovimiento)
                ? "entradas-salidas"
                : tipoMovimiento.Trim().ToLowerInvariant();
        }

        [HttpGet("reporte-historico")]
        [Authorize(Policy = "DashboardConsulta")]
        [Authorize(Policy = "MovimientosConsulta")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> ObtenerReporteHistorico(
            [FromQuery] DateOnly? desde,
            [FromQuery] DateOnly? hasta,
            [FromQuery] string? tipoMovimiento,
            [FromQuery] int pagina = 1,
            [FromQuery] int tamanoPagina = 15,
            CancellationToken cancellationToken = default)
        {
            var errorRango = ValidarRangoFechas(desde, hasta, 30, out var fechaDesde, out var fechaHasta);
            if (errorRango != null)
            {
                return BadRequest(new { message = errorRango });
            }

            var filtroTipo = NormalizarFiltroTipoReporte(tipoMovimiento);
            if (!FiltrosTipoReporteValidos.Contains(filtroTipo))
            {
                return BadRequest(new { message = "El tipo de movimiento seleccionado no es válido." });
            }

            var filas = await ConsultarReporteHistoricoAsync(fechaDesde, fechaHasta, filtroTipo, cancellationToken);

            tamanoPagina = Math.Clamp(tamanoPagina, 5, 100);
            var totalPaginas = Math.Max(1, (int)Math.Ceiling(filas.Count / (double)tamanoPagina));
            pagina = Math.Clamp(pagina, 1, totalPaginas);

            var entradas = filas.Where(f => f.Tipo == "Entrada").ToList();
            var salidas = filas.Where(f => f.Tipo == "Salida").ToList();
            var ajustes = filas.Where(f => f.Tipo == "Ajuste").ToList();

            var unidadesEntrada = entradas.Sum(f => Math.Abs(f.Cantidad));
            var unidadesSalida = salidas.Sum(f => Math.Abs(f.Cantidad));
            var ajusteNeto = ajustes.Sum(f => f.Cantidad);

            var items = filas
                .Skip((pagina - 1) * tamanoPagina)
                .Take(tamanoPagina)
                .Select(f => new
                {
                    f.IdMovimiento,
                    f.Fecha,
                    f.Producto,
                    f.Sku,
                    f.Tipo,
                    f.Cantidad,
                    f.StockResultante,
                    f.Motivo,
                    f.Responsable
                })
                .ToList();

            return Ok(new
            {
                filtroAplicado = new
                {
                    desde = fechaDesde.ToString("yyyy-MM-dd"),
                    hasta = fechaHasta.ToString("yyyy-MM-dd"),
                    tipoMovimiento = filtroTipo
                },
                kpis = new
                {
                    totalRegistros = filas.Count,
                    transaccionesEntrada = entradas.Count,
                    unidadesEntrada,
                    transaccionesSalida = salidas.Count,
                    unidadesSalida,
                    transaccionesAjuste = ajustes.Count,
                    ajusteNeto,
                    movimientoNeto = unidadesEntrada - unidadesSalida + ajusteNeto
                },
                paginacion = new
                {
                    pagina,
                    tamanoPagina,
                    totalPaginas,
                    totalRegistros = filas.Count,
                    desdeRegistro = filas.Count == 0 ? 0 : ((pagina - 1) * tamanoPagina) + 1,
                    hastaRegistro = Math.Min(pagina * tamanoPagina, filas.Count)
                },
                items
            });
        }

        private static string CsvCelda(string? valor)
        {
            var texto = valor ?? string.Empty;

            // Evita que Excel interprete texto escrito por usuarios como fórmula.
            if (texto.Length > 0 && "=+-@\t\r".Contains(texto[0]))
            {
                texto = "'" + texto;
            }

            if (texto.Contains(';') || texto.Contains('"') || texto.Contains('\n') || texto.Contains('\r'))
            {
                texto = "\"" + texto.Replace("\"", "\"\"") + "\"";
            }

            return texto;
        }

        [HttpGet("reporte-historico/exportar")]
        [Authorize(Policy = "DashboardConsulta")]
        [Authorize(Policy = "MovimientosConsulta")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> ExportarReporteHistorico(
            [FromQuery] DateOnly? desde,
            [FromQuery] DateOnly? hasta,
            [FromQuery] string? tipoMovimiento,
            CancellationToken cancellationToken = default)
        {
            var errorRango = ValidarRangoFechas(desde, hasta, 30, out var fechaDesde, out var fechaHasta);
            if (errorRango != null)
            {
                return BadRequest(new { message = errorRango });
            }

            var filtroTipo = NormalizarFiltroTipoReporte(tipoMovimiento);
            if (!FiltrosTipoReporteValidos.Contains(filtroTipo))
            {
                return BadRequest(new { message = "El tipo de movimiento seleccionado no es válido." });
            }

            var filas = await ConsultarReporteHistoricoAsync(fechaDesde, fechaHasta, filtroTipo, cancellationToken);
            var invariante = System.Globalization.CultureInfo.InvariantCulture;

            var sb = new StringBuilder();
            sb.AppendLine("Fecha;Hora;SKU;Producto;Tipo;Cantidad;Stock resultante;Motivo;Responsable");

            foreach (var f in filas)
            {
                sb.Append(f.Fecha.ToString("yyyy-MM-dd", invariante)).Append(';')
                  .Append(f.Fecha.ToString("HH:mm", invariante)).Append(';')
                  .Append(CsvCelda(f.Sku)).Append(';')
                  .Append(CsvCelda(f.Producto)).Append(';')
                  .Append(f.Tipo).Append(';')
                  .Append(f.Cantidad.ToString(invariante)).Append(';')
                  .Append(f.StockResultante.ToString(invariante)).Append(';')
                  .Append(CsvCelda(f.Motivo)).Append(';')
                  .Append(CsvCelda(f.Responsable))
                  .AppendLine();
            }

            var contenido = Encoding.UTF8.GetPreamble()
                .Concat(Encoding.UTF8.GetBytes(sb.ToString()))
                .ToArray();

            var nombreArchivo = $"reporte_movimientos_{fechaDesde:yyyyMMdd}_{fechaHasta:yyyyMMdd}.csv";
            return File(contenido, "text/csv; charset=utf-8", nombreArchivo);
        }
    }
}
