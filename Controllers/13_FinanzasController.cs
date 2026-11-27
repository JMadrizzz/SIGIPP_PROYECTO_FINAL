
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SIGIPP.Data;

namespace SIGIPP.Controllers
{
    [Route("api/finanzas")]
    [ApiController]
    [Authorize(Policy = "FinanzasConsulta")]
    [ResponseCache(
        NoStore = true,
        Location = ResponseCacheLocation.None
    )]
    public class FinanzasController : ControllerBase
    {
        private readonly SIGIPPContext _context;

        public FinanzasController(SIGIPPContext context)
        {
            _context = context;
        }

        private sealed record PrecioHistorico(
            int IdProducto,
            DateTime FechaInicio,
            DateTime FechaFin,
            decimal PrecioVenta,
            decimal CostoUnitario
        );

        private sealed record SalidaValorada(
            int IdMovimiento,
            int IdProducto,
            DateTime Fecha,
            string Producto,
            int Cantidad,
            string Motivo,
            bool EsVenta,
            decimal PrecioVenta,
            decimal CostoUnitario
        );

        private async Task<List<PrecioHistorico>> ObtenerPreciosHistoricosAsync(
            CancellationToken cancellationToken)
        {
            var historico = new List<PrecioHistorico>();

            var conexion = _context.Database.GetDbConnection();

            var cerrarConexion =
                conexion.State != ConnectionState.Open;

            if (cerrarConexion)
            {
                await conexion.OpenAsync(cancellationToken);
            }

            try
            {
                using (var verificacion = conexion.CreateCommand())
                {
                    verificacion.CommandText =
                        "SELECT CASE WHEN OBJECT_ID(N'dbo.PrecioHistoricoEstimado', N'U') IS NULL THEN 0 ELSE 1 END";

                    var existe = Convert.ToInt32(
                        await verificacion.ExecuteScalarAsync(
                            cancellationToken
                        )
                    );

                    if (existe == 0)
                    {
                        return historico;
                    }
                }

                using var comando = conexion.CreateCommand();

                comando.CommandText = @"
                    SELECT
                        IdProducto,
                        FechaInicio,
                        FechaFin,
                        PrecioVentaEstimado,
                        CostoUnitarioEstimado
                    FROM dbo.PrecioHistoricoEstimado
                    ORDER BY IdProducto, FechaInicio";

                using var lector =
                    await comando.ExecuteReaderAsync(
                        cancellationToken
                    );

                while (await lector.ReadAsync(cancellationToken))
                {
                    historico.Add(
                        new PrecioHistorico(
                            lector.GetInt32(0),
                            lector.GetDateTime(1),
                            lector.GetDateTime(2),
                            lector.GetDecimal(3),
                            lector.GetDecimal(4)
                        )
                    );
                }
            }
            finally
            {
                if (cerrarConexion)
                {
                    await conexion.CloseAsync();
                }
            }

            return historico;
        }

        private static (decimal Precio, decimal Costo) ObtenerPrecioEnFecha(
            int idProducto,
            DateTime fecha,
            decimal precioActual,
            decimal costoActual,
            IReadOnlyDictionary<int, List<PrecioHistorico>> historicos)
        {
            if (
                !historicos.TryGetValue(idProducto, out var registros) ||
                registros.Count == 0
            )
            {
                return (precioActual, costoActual);
            }

            var fechaSolo = fecha.Date;

            var vigente = registros.LastOrDefault(registro =>
                registro.FechaInicio.Date <= fechaSolo &&
                registro.FechaFin.Date >= fechaSolo
            );

            if (vigente != null)
            {
                return (
                    vigente.PrecioVenta,
                    vigente.CostoUnitario
                );
            }

            var anterior = registros.LastOrDefault(registro =>
                registro.FechaInicio.Date <= fechaSolo
            );

            if (anterior != null)
            {
                return (
                    anterior.PrecioVenta,
                    anterior.CostoUnitario
                );
            }

            return (precioActual, costoActual);
        }

        [HttpGet("resumen")]
        public async Task<IActionResult> ObtenerResumen(
            [FromQuery] DateOnly? desde,
            [FromQuery] DateOnly? hasta,
            [FromQuery] int? idProducto,
            [FromQuery] string? categoria,
            CancellationToken cancellationToken)
        {
            if (idProducto.HasValue && idProducto.Value <= 0)
            {
                return BadRequest(new
                {
                    message = "El producto seleccionado no es válido."
                });
            }

            var categoriasPermitidas = new[]
            {
                "Estética",
                "Herramientas",
                "Collares, correas y arneses",
                "Ropa y accesorios",
                "Camas",
                "Juguetes",
                "Alimentación"
            };

            categoria = string.IsNullOrWhiteSpace(categoria) ||
                        string.Equals(
                            categoria,
                            "todas",
                            StringComparison.OrdinalIgnoreCase
                        )
                ? null
                : categoria.Trim();

            if (
                categoria != null &&
                !categoriasPermitidas.Contains(
                    categoria,
                    StringComparer.OrdinalIgnoreCase
                )
            )
            {
                return BadRequest(new
                {
                    message = "La categoría seleccionada no es válida."
                });
            }

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var fechaHasta = hasta ?? hoy;
            var fechaDesde = desde ?? fechaHasta;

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

            var inicio = fechaDesde.ToDateTime(TimeOnly.MinValue);

            var finExclusivo = fechaHasta
                .AddDays(1)
                .ToDateTime(TimeOnly.MinValue);

            int? idCategoria = null;

            if (categoria != null)
            {
                var categoriaEnBase = await _context.Categorias
                    .AsNoTracking()
                    .Where(c =>
                        c.Nombre == categoria &&
                        c.Estado == 1
                    )
                    .Select(c => new
                    {
                        c.IdCategoria,
                        c.Nombre
                    })
                    .FirstOrDefaultAsync(cancellationToken);

                if (categoriaEnBase == null)
                {
                    return BadRequest(new
                    {
                        message =
                            $"No existe una categoría activa con el nombre '{categoria}' en SIGIPP."
                    });
                }

                idCategoria = categoriaEnBase.IdCategoria;
                categoria = categoriaEnBase.Nombre;
            }

            var productos = await _context.Productos
                .AsNoTracking()
                .Where(producto =>
                    (
                        !idProducto.HasValue ||
                        producto.IdProducto == idProducto.Value
                    ) &&
                    (
                        !idCategoria.HasValue ||
                        producto.IdCategoria == idCategoria.Value
                    )
                )
                .OrderBy(producto => producto.Nombre)
                .Select(producto => new
                {
                    producto.IdProducto,
                    producto.SKU,
                    producto.Nombre,

                    Categoria = producto.Categoria == null
                        ? "Sin categoría"
                        : producto.Categoria.Nombre,

                    producto.Precio,
                    producto.MargenPorcentaje,
                    producto.CostoUnitario,
                    producto.StockActual,
                    producto.Estado
                })
                .ToListAsync(cancellationToken);

            var productosPorId = productos.ToDictionary(
                producto => producto.IdProducto
            );

            var idsProductosFiltrados = productosPorId.Keys.ToList();

            var preciosHistoricos =
                await ObtenerPreciosHistoricosAsync(
                    cancellationToken
                );

            var historicosPorProducto = preciosHistoricos
                .GroupBy(precio => precio.IdProducto)
                .ToDictionary(
                    grupo => grupo.Key,
                    grupo => grupo
                        .OrderBy(precio => precio.FechaInicio)
                        .ToList()
                );

            var salidas = await _context.MovimientosInventario
                .AsNoTracking()
                .Where(movimiento =>
                    movimiento.TipoMovimiento == "Salida" &&
                    idsProductosFiltrados.Contains(
                        movimiento.IdProducto
                    ) &&
                    movimiento.Fecha >= inicio &&
                    movimiento.Fecha < finExclusivo
                )
                .Select(movimiento => new
                {
                    movimiento.IdMovimiento,
                    movimiento.IdProducto,
                    movimiento.Fecha,
                    movimiento.Cantidad,
                    movimiento.Motivo
                })
                .ToListAsync(cancellationToken);

            var salidasValoradas = salidas
                .Where(salida =>
                    productosPorId.ContainsKey(salida.IdProducto)
                )
                .Select(salida =>
                {
                    var producto =
                        productosPorId[salida.IdProducto];

                    var importes = ObtenerPrecioEnFecha(
                        producto.IdProducto,
                        salida.Fecha,
                        producto.Precio,
                        producto.CostoUnitario,
                        historicosPorProducto
                    );

                    return new SalidaValorada(
                        salida.IdMovimiento,
                        salida.IdProducto,
                        salida.Fecha,
                        producto.Nombre,
                        salida.Cantidad,
                        salida.Motivo ?? string.Empty,

                        (salida.Motivo ?? string.Empty)
                            .Contains(
                                "venta",
                                StringComparison.OrdinalIgnoreCase
                            ),

                        importes.Precio,
                        importes.Costo
                    );
                })
                .ToList();

            var ventas = salidasValoradas
                .Where(salida => salida.EsVenta)
                .ToList();

            var salidasNoVenta = salidasValoradas
                .Where(salida => !salida.EsVenta)
                .ToList();

            var ventasPorProducto = ventas
                .GroupBy(venta => venta.IdProducto)
                .ToDictionary(
                    grupo => grupo.Key,
                    grupo => new
                    {
                        Unidades = grupo.Sum(
                            venta => venta.Cantidad
                        ),

                        Ventas = grupo.Sum(
                            venta =>
                                venta.PrecioVenta *
                                venta.Cantidad
                        ),

                        Costos = grupo.Sum(
                            venta =>
                                venta.CostoUnitario *
                                venta.Cantidad
                        )
                    }
                );

            var movimientosHastaFecha =
                await _context.MovimientosInventario
                    .AsNoTracking()
                    .Where(movimiento =>
                        movimiento.Fecha < finExclusivo &&
                        idsProductosFiltrados.Contains(
                            movimiento.IdProducto
                        )
                    )
                    .Select(movimiento => new
                    {
                        movimiento.IdProducto,
                        movimiento.IdMovimiento,
                        movimiento.Fecha,
                        movimiento.StockResultante
                    })
                    .ToListAsync(cancellationToken);

            var stockAlCierre = movimientosHastaFecha
                .GroupBy(movimiento => movimiento.IdProducto)
                .ToDictionary(
                    grupo => grupo.Key,
                    grupo => grupo
                        .OrderByDescending(movimiento =>
                            movimiento.Fecha
                        )
                        .ThenByDescending(movimiento =>
                            movimiento.IdMovimiento
                        )
                        .First()
                        .StockResultante
                );

            var esFechaActual = fechaHasta == hoy;

            var productosFinancieros = productos
                .Select(producto =>
                {
                    ventasPorProducto.TryGetValue(
                        producto.IdProducto,
                        out var resultado
                    );

                    var importes = ObtenerPrecioEnFecha(
                        producto.IdProducto,
                        fechaHasta.ToDateTime(
                            TimeOnly.MinValue
                        ),
                        producto.Precio,
                        producto.CostoUnitario,
                        historicosPorProducto
                    );

                    var stock =
                        stockAlCierre.TryGetValue(
                            producto.IdProducto,
                            out var saldo
                        )
                            ? saldo
                            : esFechaActual
                                ? producto.StockActual
                                : 0;

                    return new
                    {
                        producto.IdProducto,
                        producto.SKU,
                        producto.Nombre,
                        producto.Categoria,
                        producto.Estado,

                        precio = importes.Precio,
                        costoUnitario = importes.Costo,
                        gananciaUnitaria =
                            importes.Precio - importes.Costo,

                        producto.MargenPorcentaje,

                        stockActual = stock,

                        unidadesVendidas =
                            resultado?.Unidades ?? 0,

                        ventasEstimadas =
                            resultado?.Ventas ?? 0m,

                        costoMercaderiaEstimada =
                            resultado?.Costos ?? 0m,

                        gananciaBrutaEstimada =
                            (resultado?.Ventas ?? 0m) -
                            (resultado?.Costos ?? 0m),

                        valorInventarioCosto =
                            importes.Costo * stock,

                        valorInventarioVenta =
                            importes.Precio * stock
                    };
                })
                .ToList();

            var resumenPorDia = ventas
                .GroupBy(venta =>
                    DateOnly.FromDateTime(venta.Fecha)
                )
                .ToDictionary(
                    grupo => grupo.Key,
                    grupo => new
                    {
                        Ventas = grupo.Sum(
                            venta =>
                                venta.PrecioVenta *
                                venta.Cantidad
                        ),

                        Costos = grupo.Sum(
                            venta =>
                                venta.CostoUnitario *
                                venta.Cantidad
                        )
                    }
                );

            var totalDias =
                fechaHasta.DayNumber -
                fechaDesde.DayNumber + 1;

            var tendenciaDiaria = Enumerable
                .Range(0, totalDias)
                .Select(indice =>
                    fechaDesde.AddDays(indice)
                )
                .Select(fecha =>
                {
                    resumenPorDia.TryGetValue(
                        fecha,
                        out var cifras
                    );

                    return new
                    {
                        fecha = fecha.ToString("yyyy-MM-dd"),

                        ventas =
                            cifras?.Ventas ?? 0m,

                        costoMercaderia =
                            cifras?.Costos ?? 0m
                    };
                })
                .ToList();

            var movimientosSalida = salidasValoradas
                .OrderByDescending(salida => salida.Fecha)
                .ThenByDescending(salida =>
                    salida.IdMovimiento
                )
                .Take(100)
                .Select(salida => new
                {
                    salida.IdMovimiento,
                    salida.Fecha,
                    salida.IdProducto,

                    producto = salida.Producto,

                    salida.Cantidad,
                    salida.EsVenta,

                    costoSalidaEstimado =
                        salida.CostoUnitario *
                        salida.Cantidad,

                    ventaEstimada = salida.EsVenta
                        ? (decimal?)(
                            salida.PrecioVenta *
                            salida.Cantidad
                        )
                        : null,

                    salida.Motivo
                });

            return Ok(new
            {
                filtroAplicado = new
                {
                    categoria = categoria ?? "todas",
                    idCategoria,
                    totalProductos = productos.Count
                },

                periodo = new
                {
                    desde = fechaDesde.ToString("yyyy-MM-dd"),
                    hasta = fechaHasta.ToString("yyyy-MM-dd")
                },

                indicadores = new
                {
                    ventasEstimadas = ventas.Sum(
                        venta =>
                            venta.PrecioVenta *
                            venta.Cantidad
                    ),

                    costoMercaderiaEstimada = ventas.Sum(
                        venta =>
                            venta.CostoUnitario *
                            venta.Cantidad
                    ),

                    gananciaBrutaEstimada = ventas.Sum(
                        venta =>
                            (
                                venta.PrecioVenta -
                                venta.CostoUnitario
                            ) *
                            venta.Cantidad
                    ),

                    unidadesVendidas = ventas.Sum(
                        venta => venta.Cantidad
                    ),

                    valorInventarioCosto =
                        productosFinancieros.Sum(
                            producto =>
                                producto.valorInventarioCosto
                        ),

                    valorInventarioVenta =
                        productosFinancieros.Sum(
                            producto =>
                                producto.valorInventarioVenta
                        ),

                    salidasNoVenta = salidasNoVenta.Count,

                    costoSalidasNoVentaEstimado =
                        salidasNoVenta.Sum(
                            salida =>
                                salida.CostoUnitario *
                                salida.Cantidad
                        )
                },

                preciosHistoricosDisponibles =
                    preciosHistoricos.Count > 0,

                productos = productosFinancieros,

                tendenciaDiaria,

                movimientosSalida
            });
        }
    }
}
