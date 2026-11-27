// ============================================================================
// SIGIPP - MÓDULO DE ANALÍTICA E INTELIGENCIA DE INVENTARIOS (DASHBOARDS 3 A 6)
// Dashboard 3: Análisis de Productos y Movimientos
// Dashboard 4: Disponibilidad y Reposición
// Dashboard 5: Rotación y Consumo (HU-06)
// Dashboard 6: Reportes Históricos de Movimientos (HU-07)
// ============================================================================

(function () {
    'use strict';

    const el = id => document.getElementById(id);

    const fmtMoneda = new Intl.NumberFormat('es-CR', {
        style: 'currency',
        currency: 'CRC',
        maximumFractionDigits: 0
    });

    const fmtNumero = new Intl.NumberFormat('es-CR', {
        maximumFractionDigits: 0
    });

    const fmtDecimal = new Intl.NumberFormat('es-CR', {
        minimumFractionDigits: 1,
        maximumFractionDigits: 2
    });

    const num = v => (Number.isFinite(Number(v)) ? Number(v) : 0);

    const fechaIsoLocal = d =>
        `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

    const formatearFechaCorta = valor => {
        if (!valor) return 'Sin registros';
        const d = new Date(valor);
        if (Number.isNaN(d.getTime())) return String(valor);
        return d.toLocaleDateString('es-CR', {
            day: '2-digit',
            month: 'short',
            year: 'numeric'
        });
    };

    const chartsAnalitica = {};

    function renderChart(clave, canvasId, config) {
        if (chartsAnalitica[clave]) {
            chartsAnalitica[clave].destroy();
            chartsAnalitica[clave] = null;
        }
        const canvas = el(canvasId);
        if (!canvas || typeof Chart === 'undefined') return;
        chartsAnalitica[clave] = new Chart(canvas, config);
    }

    function toggleEmpty(emptyId, mostrar) {
        const nodo = el(emptyId);
        if (!nodo) return;
        nodo.classList.toggle('visible', Boolean(mostrar));
    }

    // ========================================================================
    // ESTADO Y LÓGICA DE DASHBOARD 3: ANÁLISIS DE PRODUCTOS Y MOVIMIENTOS
    // ========================================================================
    let d3Inicializado = false;
    let d3Controlador = null;
    let d3Timer = null;
    let d3DatosActuales = null;
    let d3PaginaActual = 1;
    const d3TamanoPagina = 10;

    function configurarFechasPorDefectoD3(diasAtras = 180) {
        const hoy = new Date();
        const inicio = new Date(hoy);
        inicio.setDate(hoy.getDate() - (diasAtras - 1));

        const inputDesde = el('d3-desde');
        const inputHasta = el('d3-hasta');
        if (!inputDesde || !inputHasta) return;

        const maxIso = fechaIsoLocal(hoy);
        inputDesde.max = maxIso;
        inputHasta.max = maxIso;
        inputDesde.value = fechaIsoLocal(inicio);
        inputHasta.value = maxIso;
    }

    function programarConsultaD3() {
        clearTimeout(d3Timer);
        d3Timer = setTimeout(() => cargarDashboard3(), 160);
    }

    function mostrarAvisoD3(mensaje) {
        const box = el('d3-warning');
        if (!box) return;
        box.textContent = mensaje || '';
        box.style.display = mensaje ? 'block' : 'none';
    }

    function poblarSelectCategorias(selectId, categorias) {
        const sel = el(selectId);
        if (!sel) return;
        const valorPrevio = sel.value;
        sel.innerHTML = '<option value="">Todas las categorías</option>';
        for (const c of categorias || []) {
            const opt = document.createElement('option');
            opt.value = String(c.idCategoria);
            opt.textContent = c.nombre;
            sel.appendChild(opt);
        }
        if ([...sel.options].some(o => o.value === valorPrevio)) {
            sel.value = valorPrevio;
        }
    }

    function poblarSelectorProductoEvolucion(productos, idSeleccionado) {
        const sel = el('d3-producto-evolucion');
        if (!sel) return;
        sel.innerHTML = '';
        if (!productos || !productos.length) {
            const opt = document.createElement('option');
            opt.value = '';
            opt.textContent = 'Sin productos disponibles';
            sel.appendChild(opt);
            return;
        }
        for (const p of productos) {
            const opt = document.createElement('option');
            opt.value = String(p.idProducto);
            opt.textContent = `${p.nombre} (${p.sku}) · ${p.categoria}`;
            sel.appendChild(opt);
        }
        if (idSeleccionado && [...sel.options].some(o => o.value === String(idSeleccionado))) {
            sel.value = String(idSeleccionado);
        }
    }

    function renderizarRankingD3() {
        if (!d3DatosActuales || !d3DatosActuales.rankings) return;
        const criterio = el('d3-ranking-criterio')?.value || 'topSalidas';
        const lista = d3DatosActuales.rankings[criterio] || [];

        toggleEmpty('d3-empty-ranking', lista.length === 0);

        let etiquetaDataset = 'Unidades de salida total';
        let colorBarra = '#d81b60';
        let extractorValor = x => num(x.salidasTotalesUnidades);

        if (criterio === 'topDemanda') {
            etiquetaDataset = 'Unidades de demanda real (Venta + Grooming)';
            colorBarra = '#ad1457';
            extractorValor = x => num(x.salidasDemandaUnidades);
        } else if (criterio === 'topEntradas') {
            etiquetaDataset = 'Unidades ingresadas (Entradas)';
            colorBarra = '#2e7d32';
            extractorValor = x => num(x.entradasUnidades);
        } else if (criterio === 'topFrecuencia') {
            etiquetaDataset = 'Cantidad de transacciones registradas';
            colorBarra = '#1565c0';
            extractorValor = x => num(x.totalMovimientos);
        }

        renderChart('d3Ranking', 'd3-chart-ranking', {
            type: 'bar',
            data: {
                labels: lista.map(x => `${x.nombre.length > 24 ? x.nombre.slice(0, 24) + '…' : x.nombre} (${x.sku})`),
                datasets: [
                    {
                        label: etiquetaDataset,
                        data: lista.map(extractorValor),
                        backgroundColor: colorBarra,
                        borderRadius: 5,
                        barThickness: 18
                    }
                ]
            },
            options: {
                indexAxis: 'y',
                responsive: true,
                maintainAspectRatio: false,
                plugins: {
                    legend: { display: false },
                    tooltip: {
                        callbacks: {
                            afterLabel: ctx => {
                                const item = lista[ctx.dataIndex];
                                if (!item) return '';
                                return [
                                    `Categoría: ${item.categoria}`,
                                    `Entradas: ${item.entradasUnidades} uds (${item.entradasTransacciones} movs)`,
                                    `Salidas Venta/Serv.: ${item.salidasDemandaUnidades} uds | Otras: ${item.salidasOtrasUnidades} uds`,
                                    `Stock actual: ${item.stockActual} (Mín: ${item.stockMinimo})`
                                ];
                            }
                        }
                    }
                },
                scales: {
                    x: { beginAtZero: true, ticks: { precision: 0 } },
                    y: { grid: { display: false }, ticks: { font: { size: 11 } } }
                }
            }
        });
    }

    function renderizarTablaProductosD3() {
        const tbody = el('d3-tabla-productos');
        if (!tbody) return;
        tbody.replaceChildren();

        const base = d3DatosActuales?.tablaProductos || [];
        const filtroAbc = el('d3-tabla-filtro-abc')?.value || 'todos';
        const filtroAct = el('d3-tabla-filtro-act')?.value || 'todos';
        const orden = el('d3-tabla-orden')?.value || 'salidasDesc';

        let filtrados = base.filter(item => {
            if (filtroAbc !== 'todos' && item.claseAbc !== filtroAbc) return false;
            if (filtroAct !== 'todos' && item.estadoActividad !== filtroAct) return false;
            return true;
        });

        filtrados.sort((a, b) => {
            switch (orden) {
                case 'demandaDesc':
                    return num(b.salidasDemandaUnidades) - num(a.salidasDemandaUnidades) || a.nombre.localeCompare(b.nombre);
                case 'entradasDesc':
                    return num(b.entradasUnidades) - num(a.entradasUnidades) || a.nombre.localeCompare(b.nombre);
                case 'frecuenciaDesc':
                    return num(b.totalMovimientos) - num(a.totalMovimientos) || a.nombre.localeCompare(b.nombre);
                case 'diasSinMovDesc':
                    return num(b.diasSinMovimiento ?? 9999) - num(a.diasSinMovimiento ?? 9999) || a.nombre.localeCompare(b.nombre);
                case 'nombreAsc':
                    return a.nombre.localeCompare(b.nombre);
                case 'salidasDesc':
                default:
                    return num(b.salidasTotalesUnidades) - num(a.salidasTotalesUnidades) ||
                           num(b.totalMovimientos) - num(a.totalMovimientos) ||
                           a.nombre.localeCompare(b.nombre);
            }
        });

        const totalPaginas = Math.max(1, Math.ceil(filtrados.length / d3TamanoPagina));
        if (d3PaginaActual > totalPaginas) d3PaginaActual = totalPaginas;

        const inicio = (d3PaginaActual - 1) * d3TamanoPagina;
        const pagina = filtrados.slice(inicio, inicio + d3TamanoPagina);

        if (!pagina.length) {
            const tr = tbody.insertRow();
            const td = tr.insertCell();
            td.colSpan = 12;
            td.className = 'an-empty-cell';
            td.textContent = 'No se encontraron productos que coincidan con los criterios seleccionados.';
        } else {
            for (const item of pagina) {
                const tr = tbody.insertRow();

                // Producto y SKU
                const tdProd = tr.insertCell();
                tdProd.innerHTML = `<div class="an-prod-name">${escapeHtml(item.nombre)}</div>
                    <div class="an-prod-sku">${escapeHtml(item.sku)} · <span class="${item.estadoCodigo === 1 ? 'an-text-ok' : 'an-text-muted'}">${escapeHtml(item.estadoCatalogo)}</span></div>`;

                // Categoría
                const tdCat = tr.insertCell();
                tdCat.textContent = item.categoria;

                // Entradas
                const tdEnt = tr.insertCell();
                tdEnt.innerHTML = `<strong>${fmtNumero.format(item.entradasUnidades)}</strong> <span class="an-sub-cell">(${item.entradasTransacciones} mov)</span>`;

                // Salidas Demanda Real (Venta + Grooming)
                const tdDem = tr.insertCell();
                tdDem.innerHTML = `<strong>${fmtNumero.format(item.salidasDemandaUnidades)}</strong>
                    <div class="an-sub-cell">Venta: ${item.salidasVentaUnidades} · Serv: ${item.salidasServicioUnidades}</div>`;

                // Otras Salidas (Merma, Devolución, Muestra)
                const tdOtras = tr.insertCell();
                tdOtras.textContent = fmtNumero.format(item.salidasOtrasUnidades);

                // Ajustes
                const tdAju = tr.insertCell();
                const signoAju = item.ajustesNetoUnidades > 0 ? '+' : '';
                tdAju.innerHTML = `${signoAju}${fmtNumero.format(item.ajustesNetoUnidades)} <span class="an-sub-cell">(${item.ajustesTransacciones})</span>`;

                // Movimiento Neto
                const tdNeto = tr.insertCell();
                const signoNeto = item.movimientoNeto > 0 ? '+' : '';
                tdNeto.className = item.movimientoNeto > 0 ? 'an-pos' : item.movimientoNeto < 0 ? 'an-neg' : '';
                tdNeto.textContent = `${signoNeto}${fmtNumero.format(item.movimientoNeto)}`;

                // Frecuencia y intervalo promedio
                const tdFrec = tr.insertCell();
                const intervaloTxt = item.diasPromedioEntreMovimientos !== null && item.diasPromedioEntreMovimientos !== undefined
                    ? `Cada ${fmtDecimal.format(item.diasPromedioEntreMovimientos)} d`
                    : '—';
                tdFrec.innerHTML = `<strong>${item.totalMovimientos}</strong> ev.<div class="an-sub-cell">${intervaloTxt}</div>`;

                // Velocidad diaria y rotación
                const tdVel = tr.insertCell();
                const rotTxt = item.rotacionOperativa !== null && item.rotacionOperativa !== undefined
                    ? `Rot: ${fmtDecimal.format(item.rotacionOperativa)}x`
                    : 'Rot: —';
                tdVel.innerHTML = `${fmtDecimal.format(item.velocidadSalidaDiaria)} u/d<div class="an-sub-cell">${rotTxt}</div>`;

                // Último movimiento y días sin actividad
                const tdUlt = tr.insertCell();
                const diasTxt = item.diasSinMovimiento !== null && item.diasSinMovimiento !== undefined
                    ? `Hace ${item.diasSinMovimiento} d`
                    : 'Sin historial';
                tdUlt.innerHTML = `${formatearFechaCorta(item.ultimoMovimientoFecha)}<div class="an-sub-cell">${diasTxt}</div>`;

                // Clasificación ABC
                const tdAbc = tr.insertCell();
                const badgeAbcClass =
                    item.claseAbc === 'A' ? 'an-badge-abc-a' :
                    item.claseAbc === 'B' ? 'an-badge-abc-b' :
                    item.claseAbc === 'C' ? 'an-badge-abc-c' : 'an-badge-abc-none';
                tdAbc.innerHTML = `<span class="an-badge ${badgeAbcClass}">${escapeHtml(item.claseAbc)}</span>
                    <div class="an-sub-cell">${fmtDecimal.format(item.participacionDemandaPct)}% dem.</div>`;

                // Estado de Actividad
                const tdEst = tr.insertCell();
                const badgeActClass =
                    item.estadoActividad === 'Alta actividad' ? 'an-badge-ok' :
                    item.estadoActividad === 'Actividad regular' ? 'an-badge-info' :
                    item.estadoActividad === 'Movimiento lento' ? 'an-badge-warn' : 'an-badge-neutral';
                tdEst.innerHTML = `<span class="an-badge ${badgeActClass}">${escapeHtml(item.estadoActividad)}</span>`;
            }
        }

        const infoPag = el('d3-paginacion-info');
        if (infoPag) {
            infoPag.textContent = `Mostrando ${filtrados.length ? inicio + 1 : 0}–${Math.min(inicio + d3TamanoPagina, filtrados.length)} de ${filtrados.length} productos (Página ${d3PaginaActual} de ${totalPaginas})`;
        }
        if (el('d3-prev-page')) el('d3-prev-page').disabled = d3PaginaActual <= 1;
        if (el('d3-next-page')) el('d3-next-page').disabled = d3PaginaActual >= totalPaginas;
    }

    function mostrarDatosDashboard3(d) {
        d3DatosActuales = d;
        const k = d.kpis || {};
        const f = d.filtroAplicado || {};

        poblarSelectCategorias('d3-categoria', d.filtrosDisponibles?.categorias || []);
        poblarSelectorProductoEvolucion(d.filtrosDisponibles?.productosSelector || [], f.idProductoEvolucion);

        // Resumen de filtros aplicados
        const elAplicados = el('d3-aplicados');
        if (elAplicados) {
            elAplicados.textContent =
                `Período: ${f.desde} al ${f.hasta} (${f.diasPeriodo} días)` +
                ` · Tipo: ${f.tipoMovimiento === 'todos' ? 'Todos' : f.tipoMovimiento}` +
                ` · Umbral inactividad: ${f.diasInactividad} días` +
                ` · ${k.totalProductosCatalogo || 0} productos evaluados (${k.totalTransacciones || 0} transacciones)`;
        }

        // KPIs
        el('d3-kpi-catalogo').textContent = fmtNumero.format(num(k.totalProductosCatalogo));
        el('d3-kpi-catalogo-sub').textContent = `${num(k.productosActivos)} activos · ${num(k.productosInactivos)} inactivos`;

        el('d3-kpi-con-mov').textContent = fmtNumero.format(num(k.productosConMovimiento));
        el('d3-kpi-con-mov-sub').textContent = `${fmtDecimal.format(num(k.porcentajeConMovimiento))}% del catálogo filtrado`;

        el('d3-kpi-entradas').textContent = fmtNumero.format(num(k.unidadesEntrada));
        el('d3-kpi-entradas-sub').textContent = `${fmtNumero.format(num(k.transaccionesEntrada))} registros de entrada`;

        el('d3-kpi-salidas').textContent = fmtNumero.format(num(k.unidadesSalidaTotal));
        el('d3-kpi-salidas-sub').textContent =
            `Demanda: ${num(k.unidadesSalidaDemandaReal)} (Venta ${num(k.unidadesSalidaVenta)}, Serv. ${num(k.unidadesSalidaServicio)}) · Otras: ${num(k.unidadesSalidaOtras)}`;

        const neto = num(k.movimientoNeto);
        el('d3-kpi-neto').textContent = `${neto > 0 ? '+' : ''}${fmtNumero.format(neto)}`;
        const aju = num(k.unidadesAjusteNeto);
        el('d3-kpi-neto-sub').textContent = `Ajustes netos: ${aju > 0 ? '+' : ''}${aju} uds (${num(k.transaccionesAjuste)} conteos)`;

        el('d3-kpi-sin-mov').textContent = fmtNumero.format(num(k.productosSinMovimientoPeriodo));
        el('d3-kpi-sin-mov-sub').textContent =
            `Activos sin mov · 30d: ${num(k.productosSinMovimiento30d)} | 60d: ${num(k.productosSinMovimiento60d)} | 90d: ${num(k.productosSinMovimiento90d)}`;

        // Líderes por perspectiva separada
        const ls = k.liderSalida;
        el('d3-kpi-lider-salida').textContent = ls
            ? `${ls.nombre} (${ls.unidades} uds / ${ls.transacciones} sal.)`
            : 'Sin salidas en el período';

        const le = k.liderEntrada;
        el('d3-kpi-lider-entrada').textContent = le
            ? `${le.nombre} (${le.unidades} uds / ${le.transacciones} ent.)`
            : 'Sin entradas en el período';

        const lf = k.liderFrecuencia;
        el('d3-kpi-lider-frecuencia').textContent = lf
            ? `${lf.nombre} (${lf.transacciones} eventos / ${lf.unidadesTotales} uds)`
            : 'Sin movimientos en el período';

        // 1. Gráfico de Tendencia Mensual
        const serieMensual = d.tendenciaMensual || [];
        const hayMovsTendencia = serieMensual.some(x => x.transacciones > 0);
        toggleEmpty('d3-empty-tendencia', !hayMovsTendencia);
        if (el('d3-rango-tendencia')) {
            el('d3-rango-tendencia').textContent = `Evolución mensual del ${f.desde} al ${f.hasta}`;
        }

        renderChart('d3Tendencia', 'd3-chart-tendencia', {
            type: 'bar',
            data: {
                labels: serieMensual.map(x => x.etiqueta),
                datasets: [
                    {
                        label: 'Entradas (uds)',
                        data: serieMensual.map(x => x.entradas),
                        backgroundColor: '#2e7d32',
                        borderRadius: 4
                    },
                    {
                        label: 'Salidas Demanda Real (Venta + Grooming)',
                        data: serieMensual.map(x => x.salidasDemanda),
                        backgroundColor: '#d81b60',
                        borderRadius: 4
                    },
                    {
                        label: 'Otras Salidas (Merma / Devolución / Uso int.)',
                        data: serieMensual.map(x => x.salidasOtras),
                        backgroundColor: '#f57c00',
                        borderRadius: 4
                    },
                    {
                        type: 'line',
                        label: 'Movimiento Neto',
                        data: serieMensual.map(x => x.movimientoNeto),
                        borderColor: '#1565c0',
                        backgroundColor: '#1565c0',
                        borderWidth: 2,
                        tension: 0.25,
                        pointRadius: 4
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                interaction: { mode: 'index', intersect: false },
                plugins: {
                    legend: { position: 'bottom' }
                },
                scales: {
                    x: { grid: { display: false } },
                    y: { beginAtZero: true, ticks: { precision: 0 } }
                }
            }
        });

        // 2. Gráfico Top 10 Productos según selector
        renderizarRankingD3();

        // 3. Gráfico y tabla de Movimientos por Categoría
        const cats = d.movimientosPorCategoria || [];
        const hayMovsCat = cats.some(c => c.volumenUnidadesMovidas > 0);
        toggleEmpty('d3-empty-categorias', !hayMovsCat);

        renderChart('d3Categorias', 'd3-chart-categorias', {
            type: 'bar',
            data: {
                labels: cats.map(c => c.categoria),
                datasets: [
                    {
                        label: 'Entradas',
                        data: cats.map(c => c.entradasUnidades),
                        backgroundColor: '#2e7d32',
                        borderRadius: 4
                    },
                    {
                        label: 'Salidas Venta/Grooming',
                        data: cats.map(c => c.salidasVentaUnidades + c.salidasServicioUnidades),
                        backgroundColor: '#d81b60',
                        borderRadius: 4
                    },
                    {
                        label: 'Otras Salidas',
                        data: cats.map(c => c.salidasOtrasUnidades),
                        backgroundColor: '#f57c00',
                        borderRadius: 4
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                interaction: { mode: 'index', intersect: false },
                plugins: { legend: { position: 'bottom' } },
                scales: {
                    x: { grid: { display: false } },
                    y: { beginAtZero: true, ticks: { precision: 0 } }
                }
            }
        });

        const tbodyCat = el('d3-tabla-categorias');
        if (tbodyCat) {
            tbodyCat.replaceChildren();
            for (const c of cats) {
                const tr = tbodyCat.insertRow();
                tr.insertCell().textContent = c.categoria;
                tr.insertCell().textContent = `${c.productosConMovimiento}/${c.totalProductos}`;
                tr.insertCell().textContent = fmtNumero.format(c.entradasUnidades);
                tr.insertCell().textContent = fmtNumero.format(c.salidasVentaUnidades + c.salidasServicioUnidades);
                tr.insertCell().textContent = fmtNumero.format(c.salidasOtrasUnidades);
                tr.insertCell().textContent = `${fmtDecimal.format(c.concentracionUnidadesPct)}% (${c.totalTransacciones} ev.)`;
            }
        }

        // 4. Distribución por Tipo y Motivo Real de Movimiento
        const tipos = d.distribucionTiposMotivos || [];
        toggleEmpty('d3-empty-tipos', tipos.length === 0);

        const paletaTipos = [
            '#d81b60', '#2e7d32', '#1565c0', '#f57c00',
            '#8e24aa', '#00838f', '#5d4037', '#455a64', '#c62828'
        ];

        renderChart('d3Tipos', 'd3-chart-tipos', {
            type: 'doughnut',
            data: {
                labels: tipos.map(t => t.etiqueta),
                datasets: [
                    {
                        data: tipos.map(t => t.unidades),
                        backgroundColor: tipos.map((_, idx) => paletaTipos[idx % paletaTipos.length])
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                plugins: {
                    legend: { position: 'bottom', labels: { boxWidth: 12, font: { size: 11 } } }
                }
            }
        });

        const tbodyTipos = el('d3-tabla-tipos');
        if (tbodyTipos) {
            tbodyTipos.replaceChildren();
            if (!tipos.length) {
                const tr = tbodyTipos.insertRow();
                const td = tr.insertCell();
                td.colSpan = 4;
                td.className = 'an-empty-cell';
                td.textContent = 'Sin movimientos en el período.';
            } else {
                for (const t of tipos) {
                    const tr = tbodyTipos.insertRow();
                    tr.insertCell().textContent = t.etiqueta;
                    tr.insertCell().textContent = fmtNumero.format(t.transacciones);
                    tr.insertCell().textContent = fmtNumero.format(t.unidades);
                    tr.insertCell().textContent = `${fmtDecimal.format(t.porcentajeUnidades)}%`;
                }
            }
        }

        // 5. Evolución de Producto Seleccionado
        const evo = d.evolucionProductoSeleccionado || {};
        const seriesEvo = evo.series || [];
        if (el('d3-evolucion-etiqueta')) {
            el('d3-evolucion-etiqueta').textContent = evo.idProducto
                ? `${evo.nombre} (${evo.sku}) · Categoría: ${evo.categoria}`
                : 'Selecciona un producto para inspeccionar su trazabilidad mensual';
        }
        toggleEmpty('d3-empty-evolucion-prod', !evo.idProducto || seriesEvo.length === 0);

        renderChart('d3EvolucionProd', 'd3-chart-evolucion-prod', {
            type: 'bar',
            data: {
                labels: seriesEvo.map(s => s.etiqueta),
                datasets: [
                    {
                        label: 'Entradas (uds)',
                        data: seriesEvo.map(s => s.entradas),
                        backgroundColor: '#2e7d32',
                        borderRadius: 4
                    },
                    {
                        label: 'Salidas Demanda Real',
                        data: seriesEvo.map(s => s.salidasDemanda),
                        backgroundColor: '#d81b60',
                        borderRadius: 4
                    },
                    {
                        label: 'Otras Salidas',
                        data: seriesEvo.map(s => s.salidasOtras),
                        backgroundColor: '#f57c00',
                        borderRadius: 4
                    },
                    {
                        type: 'line',
                        label: 'Stock al cierre del mes',
                        data: seriesEvo.map(s => s.stockCierre),
                        borderColor: '#3949ab',
                        backgroundColor: '#3949ab',
                        borderWidth: 2,
                        tension: 0.2,
                        pointRadius: 4
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                interaction: { mode: 'index', intersect: false },
                plugins: { legend: { position: 'bottom' } },
                scales: {
                    x: { grid: { display: false } },
                    y: { beginAtZero: true, ticks: { precision: 0 } }
                }
            }
        });

        // 6. Resumen ABC y Tabla Analítica
        const abcList = d.resumenAbc || [];
        const mapAbc = Object.fromEntries(abcList.map(x => [x.clase, x]));
        if (el('d3-abc-a')) {
            const a = mapAbc['A'] || { cantidadProductos: 0, unidadesDemanda: 0 };
            el('d3-abc-a').textContent = `Clase A (80% demanda): ${a.cantidadProductos} prod. (${a.unidadesDemanda} uds)`;
        }
        if (el('d3-abc-b')) {
            const b = mapAbc['B'] || { cantidadProductos: 0, unidadesDemanda: 0 };
            el('d3-abc-b').textContent = `Clase B (15% demanda): ${b.cantidadProductos} prod. (${b.unidadesDemanda} uds)`;
        }
        if (el('d3-abc-c')) {
            const c = mapAbc['C'] || { cantidadProductos: 0, unidadesDemanda: 0 };
            el('d3-abc-c').textContent = `Clase C (5% demanda): ${c.cantidadProductos} prod. (${c.unidadesDemanda} uds)`;
        }
        if (el('d3-abc-none')) {
            const n = mapAbc['Sin demanda'] || { cantidadProductos: 0 };
            el('d3-abc-none').textContent = `Sin demanda comercial: ${n.cantidadProductos} prod.`;
        }

        d3PaginaActual = 1;
        renderizarTablaProductosD3();
    }

    async function cargarDashboard3(soloCambioProductoEvolucion = false) {
        const desde = el('d3-desde')?.value;
        const hasta = el('d3-hasta')?.value;

        if (!desde || !hasta) {
            mostrarAvisoD3('Selecciona la fecha inicial y la fecha final del período.');
            return;
        }
        if (desde > hasta) {
            mostrarAvisoD3('La fecha inicial no puede ser posterior a la fecha final.');
            return;
        }

        mostrarAvisoD3('');
        if (el('d3-loading')) el('d3-loading').textContent = 'Consultando movimientos…';

        d3Controlador?.abort();
        const controller = new AbortController();
        d3Controlador = controller;

        try {
            const params = new URLSearchParams({
                desde,
                hasta,
                diasInactividad: el('d3-inactividad')?.value || '30'
            });

            const idCat = el('d3-categoria')?.value;
            if (idCat) params.set('idCategoria', idCat);

            const est = el('d3-estado')?.value;
            if (est !== '' && est !== undefined) params.set('estadoProducto', est);

            const tipo = el('d3-tipo')?.value;
            if (tipo && tipo !== 'todos') params.set('tipoMovimiento', tipo);

            const subtipo = el('d3-subtipo')?.value;
            if (subtipo && subtipo !== 'todos') params.set('subtipoMovimiento', subtipo);

            const busq = el('d3-busqueda')?.value?.trim();
            if (busq) params.set('busqueda', busq);

            const prodEvo = el('d3-producto-evolucion')?.value;
            if (prodEvo && soloCambioProductoEvolucion) {
                params.set('idProductoEvolucion', prodEvo);
            } else if (prodEvo) {
                params.set('idProductoEvolucion', prodEvo);
            }

            const resp = await fetch(`/api/dashboard/productos-movimientos?${params.toString()}`, {
                cache: 'no-store',
                credentials: 'same-origin',
                signal: controller.signal
            });

            if (resp.status === 401) {
                location.href = '/login.html';
                return;
            }

            const data = await resp.json().catch(() => null);
            if (!resp.ok) {
                throw new Error(data?.message || 'No fue posible consultar el análisis de productos y movimientos.');
            }

            mostrarDatosDashboard3(data);
        } catch (err) {
            if (err.name === 'AbortError') return;
            mostrarAvisoD3(err.message);
            console.error(err);
        } finally {
            if (d3Controlador === controller) {
                if (el('d3-loading')) el('d3-loading').textContent = '';
                d3Controlador = null;
            }
        }
    }

    function inicializarDashboard3() {
        if (d3Inicializado) return;
        d3Inicializado = true;

        configurarFechasPorDefectoD3(180);

        for (const id of ['d3-desde', 'd3-hasta', 'd3-categoria', 'd3-estado', 'd3-tipo', 'd3-subtipo', 'd3-inactividad']) {
            el(id)?.addEventListener('change', () => programarConsultaD3());
        }

        el('d3-busqueda')?.addEventListener('input', () => programarConsultaD3());

        document.querySelectorAll('.d3-quick-btn').forEach(btn => {
            btn.addEventListener('click', () => {
                const dias = Number(btn.dataset.days) || 180;
                configurarFechasPorDefectoD3(dias);
                programarConsultaD3();
            });
        });

        el('d3-reset')?.addEventListener('click', () => {
            configurarFechasPorDefectoD3(180);
            if (el('d3-categoria')) el('d3-categoria').value = '';
            if (el('d3-estado')) el('d3-estado').value = '';
            if (el('d3-tipo')) el('d3-tipo').value = 'todos';
            if (el('d3-subtipo')) el('d3-subtipo').value = 'todos';
            if (el('d3-inactividad')) el('d3-inactividad').value = '30';
            if (el('d3-busqueda')) el('d3-busqueda').value = '';
            programarConsultaD3();
        });

        el('d3-ranking-criterio')?.addEventListener('change', () => renderizarRankingD3());

        el('d3-producto-evolucion')?.addEventListener('change', () => cargarDashboard3(true));

        for (const id of ['d3-tabla-orden', 'd3-tabla-filtro-abc', 'd3-tabla-filtro-act']) {
            el(id)?.addEventListener('change', () => {
                d3PaginaActual = 1;
                renderizarTablaProductosD3();
            });
        }

        el('d3-prev-page')?.addEventListener('click', () => {
            if (d3PaginaActual > 1) {
                d3PaginaActual--;
                renderizarTablaProductosD3();
            }
        });

        el('d3-next-page')?.addEventListener('click', () => {
            d3PaginaActual++;
            renderizarTablaProductosD3();
        });

        el('d3-form')?.addEventListener('submit', e => e.preventDefault());
    }

    // ========================================================================
    // ESTADO Y LÓGICA DE DASHBOARD 4: DISPONIBILIDAD Y REPOSICIÓN
    // ========================================================================
    let d4Inicializado = false;
    let d4Controlador = null;
    let d4Timer = null;
    let d4DatosActuales = null;
    let d4PaginaActual = 1;
    const d4TamanoPagina = 10;

    function programarConsultaD4() {
        clearTimeout(d4Timer);
        d4Timer = setTimeout(() => cargarDashboard4(), 160);
    }

    function mostrarAvisoD4(mensaje) {
        const box = el('d4-warning');
        if (!box) return;
        box.textContent = mensaje || '';
        box.style.display = mensaje ? 'block' : 'none';
    }

    function poblarSelectProveedoresD4(proveedores) {
        const sel = el('d4-proveedor');
        if (!sel) return;
        const valorPrevio = sel.value;
        sel.innerHTML = '<option value="">Todos los proveedores</option>';
        for (const p of proveedores || []) {
            const opt = document.createElement('option');
            opt.value = String(p.idProveedor);
            opt.textContent = p.nombre;
            sel.appendChild(opt);
        }
        if ([...sel.options].some(o => o.value === valorPrevio)) {
            sel.value = valorPrevio;
        }
    }

    function renderizarTablaReposicionD4() {
        const tbody = el('d4-tabla-reposicion');
        if (!tbody) return;
        tbody.replaceChildren();

        const base = d4DatosActuales?.tablaReposicion || [];
        const filtroPrio = el('d4-tabla-prioridad')?.value || 'todas';
        const orden = el('d4-tabla-orden')?.value || 'prioridadAsc';

        let filtrados = base.filter(item => {
            if (filtroPrio !== 'todas' && item.prioridadCodigo !== filtroPrio) return false;
            return true;
        });

        filtrados.sort((a, b) => {
            switch (orden) {
                case 'brechaDesc':
                    return num(b.brechaAlcanzarMinimo) - num(a.brechaAlcanzarMinimo) ||
                           num(a.prioridadOrden) - num(b.prioridadOrden);
                case 'coberturaAsc':
                    return num(a.diasCobertura ?? 99999) - num(b.diasCobertura ?? 99999) ||
                           num(a.prioridadOrden) - num(b.prioridadOrden);
                case 'consumoDesc':
                    return num(b.consumoPromedioDiario) - num(a.consumoPromedioDiario) ||
                           num(a.prioridadOrden) - num(b.prioridadOrden);
                case 'stockAsc':
                    return num(a.stockDisponible) - num(b.stockDisponible) ||
                           num(a.prioridadOrden) - num(b.prioridadOrden);
                case 'prioridadAsc':
                default:
                    return num(a.prioridadOrden) - num(b.prioridadOrden) ||
                           num(b.puntajeCriticidad) - num(a.puntajeCriticidad) ||
                           num(a.stockDisponible) - num(b.stockDisponible);
            }
        });

        const totalPaginas = Math.max(1, Math.ceil(filtrados.length / d4TamanoPagina));
        if (d4PaginaActual > totalPaginas) d4PaginaActual = totalPaginas;

        const inicio = (d4PaginaActual - 1) * d4TamanoPagina;
        const pagina = filtrados.slice(inicio, inicio + d4TamanoPagina);

        if (!pagina.length) {
            const tr = tbody.insertRow();
            const td = tr.insertCell();
            td.colSpan = 12;
            td.className = 'an-empty-cell';
            td.textContent = 'No hay productos que coincidan con los filtros de disponibilidad seleccionados.';
        } else {
            for (const item of pagina) {
                const tr = tbody.insertRow();

                // Prioridad P1..P5
                const tdPrio = tr.insertCell();
                const prioClass =
                    item.prioridadCodigo === 'P1' ? 'an-badge-p1' :
                    item.prioridadCodigo === 'P2' ? 'an-badge-p2' :
                    item.prioridadCodigo === 'P3' ? 'an-badge-p3' :
                    item.prioridadCodigo === 'P4' ? 'an-badge-p4' : 'an-badge-p5';
                tdPrio.innerHTML = `<span class="an-badge ${prioClass}" title="${escapeHtml(item.justificacionPrioridad)}">${escapeHtml(item.prioridadEtiqueta)}</span>`;

                // Producto / SKU
                const tdProd = tr.insertCell();
                tdProd.innerHTML = `<div class="an-prod-name">${escapeHtml(item.nombre)}</div>
                    <div class="an-prod-sku">${escapeHtml(item.sku)} · ${escapeHtml(item.categoria)}</div>`;

                // Proveedor asociado
                const tdProv = tr.insertCell();
                tdProv.textContent = item.proveedorAsociado;

                // Stock Físico / Reservas / Disponible
                const tdDisp = tr.insertCell();
                tdDisp.innerHTML = `<strong>${fmtNumero.format(item.stockDisponible)}</strong> uds
                    <div class="an-sub-cell">Físico: ${item.stockFisico} · Res: ${item.reservasVigentes}</div>`;

                // Stock Mínimo y Diferencia
                const tdMin = tr.insertCell();
                const difSign = item.diferenciaContraMinimo > 0 ? '+' : '';
                const difClass = item.diferenciaContraMinimo < 0 ? 'an-neg' : item.diferenciaContraMinimo === 0 ? 'an-warn-text' : 'an-pos';
                tdMin.innerHTML = `${fmtNumero.format(item.stockMinimo)} uds
                    <div class="an-sub-cell ${difClass}">Dif: ${difSign}${item.diferenciaContraMinimo}</div>`;

                // En Tránsito (OC Abiertas)
                const tdTrans = tr.insertCell();
                tdTrans.innerHTML = item.unidadesEnTransito > 0
                    ? `<strong class="an-text-info">${fmtNumero.format(item.unidadesEnTransito)} uds</strong><div class="an-sub-cell">${item.ordenesAbiertas} OC abierta(s)</div>`
                    : `<span class="an-text-muted">0 uds</span>`;

                // Brecha para alcanzar stock mínimo y sugerencia operativa
                const tdBrecha = tr.insertCell();
                if (item.brechaAlcanzarMinimo > 0 || item.cantidadSugeridaOperativa > 0) {
                    tdBrecha.innerHTML = `<strong>Faltan ${fmtNumero.format(item.brechaAlcanzarMinimo)}</strong> para mín.
                        <div class="an-sub-cell">Neta tras OC: ${item.brechaNetaTrasTransito} | Sug. (mín+1): ${item.cantidadSugeridaOperativa}</div>`;
                } else {
                    tdBrecha.innerHTML = `<span class="an-text-muted">0 uds</span>`;
                }

                // Costo estimado de reposición (al costo unitario actual)
                const tdCosto = tr.insertCell();
                tdCosto.innerHTML = item.costoEstimadoBrechaMinimo > 0
                    ? `<strong>${fmtMoneda.format(item.costoEstimadoBrechaMinimo)}</strong><div class="an-sub-cell">Sug: ${fmtMoneda.format(item.costoEstimadoSugeridaOperativa)}</div>`
                    : `<span class="an-text-muted">₡0</span>`;

                // Consumo promedio diario (Demanda Real)
                const tdCons = tr.insertCell();
                tdCons.innerHTML = `${fmtDecimal.format(item.consumoPromedioDiario)} u/día
                    <div class="an-sub-cell">${item.consumoDemandaUnidades} uds en horizonte</div>`;

                // Días de Cobertura Estimados
                const tdCob = tr.insertCell();
                if (item.stockDisponible <= 0) {
                    tdCob.innerHTML = `<strong class="an-neg">0 días (Agotado)</strong>`;
                } else if (item.diasCobertura !== null && item.diasCobertura !== undefined) {
                    const cobClass = item.diasCobertura <= 7 ? 'an-neg' : item.diasCobertura <= 15 ? 'an-warn-text' : '';
                    tdCob.innerHTML = `<strong class="${cobClass}">${fmtDecimal.format(item.diasCobertura)} días</strong>
                        <div class="an-sub-cell">${escapeHtml(item.nivelRiesgoCobertura)}</div>`;
                } else {
                    tdCob.innerHTML = `<span class="an-text-muted">Sin salidas recientes</span>`;
                }

                // Estado de Disponibilidad
                const tdEstado = tr.insertCell();
                const estBadge =
                    item.estadoDisponibilidadCodigo === 'sin-stock' ? 'an-badge-p1' :
                    item.estadoDisponibilidadCodigo === 'bajo-minimo' ? 'an-badge-p2' :
                    item.estadoDisponibilidadCodigo === 'adecuado' ? 'an-badge-ok' : 'an-badge-neutral';
                tdEstado.innerHTML = `<span class="an-badge ${estBadge}">${escapeHtml(item.estadoDisponibilidadEtiqueta)}</span>`;

                // Justificación y Acción
                const tdAccion = tr.insertCell();
                tdAccion.innerHTML = `<div class="an-justificacion">${escapeHtml(item.justificacionPrioridad)}</div>
                    ${item.prioridadOrden <= 3 ? '<a class="an-link-abastecimiento" href="/12_Abastecimiento.html"><i class="fas fa-truck-ramp-box"></i> Gestionar OC</a>' : ''}`;
            }
        }

        const infoPag = el('d4-paginacion-info');
        if (infoPag) {
            infoPag.textContent = `Mostrando ${filtrados.length ? inicio + 1 : 0}–${Math.min(inicio + d4TamanoPagina, filtrados.length)} de ${filtrados.length} productos (Página ${d4PaginaActual} de ${totalPaginas})`;
        }
        if (el('d4-prev-page')) el('d4-prev-page').disabled = d4PaginaActual <= 1;
        if (el('d4-next-page')) el('d4-next-page').disabled = d4PaginaActual >= totalPaginas;
    }

    function mostrarDatosDashboard4(d) {
        d4DatosActuales = d;
        const k = d.kpis || {};
        const f = d.filtroAplicado || {};

        poblarSelectCategorias('d4-categoria', d.filtrosDisponibles?.categorias || []);
        poblarSelectProveedoresD4(d.filtrosDisponibles?.proveedores || []);

        if (el('d4-aplicados')) {
            el('d4-aplicados').textContent =
                `Horizonte de consumo: últimos ${f.diasHorizonteConsumo} días (${f.desdeHorizonte} al ${f.hastaHorizonte})` +
                ` · Bodega: ${d.metadatosModelo?.bodegaUnicaNombre || 'Bodega Central'}` +
                ` · ${k.totalProductosEvaluados || 0} productos evaluados`;
        }

        // Alerta operativa superior
        const bannerAlerta = el('d4-alerta-critica');
        if (bannerAlerta) {
            const criticos = num(k.productosCriticosTotales);
            const cob15 = num(k.productosRiesgoCobertura15d);
            if (criticos > 0 || cob15 > 0) {
                bannerAlerta.style.display = 'flex';
                el('d4-alerta-texto').innerHTML =
                    `<strong>Atención de Abastecimiento:</strong> Se detectan <strong>${num(k.productosSinExistencias)}</strong> producto(s) agotados, ` +
                    `<strong>${num(k.productosBajoMinimoEstricto)}</strong> bajo o en stock mínimo y ` +
                    `<strong>${cob15}</strong> con cobertura estimada menor o igual a 15 días. ` +
                    `Unidades en tránsito en órdenes de compra abiertas: <strong>${num(k.unidadesEnTransitoTotal)} uds</strong>.`;
            } else {
                bannerAlerta.style.display = 'none';
            }
        }

        // 8 KPIs
        el('d4-kpi-sin-stock').textContent = fmtNumero.format(num(k.productosSinExistencias));
        el('d4-kpi-sin-stock-sub').textContent = 'Agotados (Stock disponible = 0)';

        el('d4-kpi-bajo-min').textContent = fmtNumero.format(num(k.productosBajoMinimoEstricto));
        el('d4-kpi-bajo-min-sub').textContent = 'Con existencia entre 1 y Stock Mínimo';

        el('d4-kpi-criticos').textContent = fmtNumero.format(num(k.productosCriticosTotales));
        el('d4-kpi-criticos-sub').textContent = 'Total en punto de reposición (≤ Mínimo)';

        el('d4-kpi-riesgo-pct').textContent = `${fmtDecimal.format(num(k.porcentajeEnRiesgo))}%`;
        el('d4-kpi-riesgo-pct-sub').textContent = `Cobertura ≤ 15 días: ${num(k.productosRiesgoCobertura15d)} prod.`;

        el('d4-kpi-disponible').textContent = fmtNumero.format(num(k.stockDisponibleTotal));
        el('d4-kpi-disponible-sub').textContent = `Stock físico: ${fmtNumero.format(num(k.stockFisicoTotal))} · Reservas: ${num(k.cantidadTotalReservada)}`;

        el('d4-kpi-transito').textContent = fmtNumero.format(num(k.unidadesEnTransitoTotal));
        el('d4-kpi-transito-sub').textContent = `${num(k.ordenesCompraAbiertasCount)} orden(es) de compra abierta(s)`;

        el('d4-kpi-brecha').textContent = fmtNumero.format(num(k.brechaAlcanzarMinimoTotal));
        el('d4-kpi-brecha-sub').textContent =
            `Neta tras OC: ${fmtNumero.format(num(k.brechaNetaTrasTransitoTotal))} uds · Costo est.: ${fmtMoneda.format(num(k.costoEstimadoBrechaMinimoTotal))}`;

        el('d4-kpi-baja-rotacion').textContent = fmtNumero.format(num(k.productosBajaRotacionAltaCobertura));
        el('d4-kpi-baja-rotacion-sub').textContent = `Stock adecuado activo: ${num(k.productosStockAdecuado)} prod.`;

        // 1. Estado General de Disponibilidad (Doughnut + tabla resumen)
        const estados = d.distribucionEstados || [];
        const hayEstados = estados.some(e => e.cantidad > 0);
        toggleEmpty('d4-empty-estados', !hayEstados);

        renderChart('d4Estados', 'd4-chart-estados', {
            type: 'doughnut',
            data: {
                labels: estados.map(e => e.estado),
                datasets: [
                    {
                        data: estados.map(e => e.cantidad),
                        backgroundColor: ['#c62828', '#ef6c00', '#2e7d32', '#546e7a']
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                plugins: {
                    legend: { position: 'bottom', labels: { boxWidth: 12, font: { size: 11 } } }
                }
            }
        });

        const tbodyEstados = el('d4-tabla-estados');
        if (tbodyEstados) {
            tbodyEstados.replaceChildren();
            for (const e of estados) {
                const tr = tbodyEstados.insertRow();
                tr.insertCell().textContent = e.estado;
                tr.insertCell().textContent = fmtNumero.format(e.cantidad);
                tr.insertCell().textContent = `${fmtDecimal.format(e.porcentaje)}%`;
            }
        }

        // 2. Ranking de Productos Críticos (Stock Disponible vs Stock Mínimo vs En Tránsito)
        const criticos = d.rankingCriticos || [];
        toggleEmpty('d4-empty-criticos', criticos.length === 0);

        renderChart('d4Criticos', 'd4-chart-criticos', {
            type: 'bar',
            data: {
                labels: criticos.map(x => `${x.nombre.length > 22 ? x.nombre.slice(0, 22) + '…' : x.nombre} (${x.sku})`),
                datasets: [
                    {
                        label: 'Stock Disponible Actual',
                        data: criticos.map(x => x.stockDisponible),
                        backgroundColor: '#d81b60',
                        borderRadius: 4
                    },
                    {
                        label: 'Stock Mínimo Requerido',
                        data: criticos.map(x => x.stockMinimo),
                        backgroundColor: '#fb8c00',
                        borderRadius: 4
                    },
                    {
                        label: 'Unidades en Tránsito (OC)',
                        data: criticos.map(x => x.unidadesEnTransito),
                        backgroundColor: '#1565c0',
                        borderRadius: 4
                    }
                ]
            },
            options: {
                indexAxis: 'y',
                responsive: true,
                maintainAspectRatio: false,
                interaction: { mode: 'index', intersect: false },
                plugins: { legend: { position: 'bottom' } },
                scales: {
                    x: { beginAtZero: true, ticks: { precision: 0 } },
                    y: { grid: { display: false }, ticks: { font: { size: 11 } } }
                }
            }
        });

        // 3. Riesgo de Desabastecimiento por Días de Cobertura Estimados
        const cobLista = d.rankingRiesgoCobertura || [];
        toggleEmpty('d4-empty-cobertura', cobLista.length === 0);
        if (el('d4-cobertura-kicker')) {
            el('d4-cobertura-kicker').textContent = `Cálculo sobre velocidad de demanda real en los últimos ${f.diasHorizonteConsumo} días`;
        }

        renderChart('d4Cobertura', 'd4-chart-cobertura', {
            type: 'bar',
            data: {
                labels: cobLista.map(x => `${x.nombre.length > 22 ? x.nombre.slice(0, 22) + '…' : x.nombre} (${x.sku})`),
                datasets: [
                    {
                        label: 'Días de cobertura estimados',
                        data: cobLista.map(x => num(x.diasCobertura)),
                        backgroundColor: cobLista.map(x => {
                            const dc = num(x.diasCobertura);
                            if (x.stockDisponible <= 0 || dc <= 7) return '#c62828';
                            if (dc <= 15) return '#ef6c00';
                            if (dc <= 30) return '#fbc02d';
                            return '#2e7d32';
                        }),
                        borderRadius: 4,
                        barThickness: 18
                    }
                ]
            },
            options: {
                indexAxis: 'y',
                responsive: true,
                maintainAspectRatio: false,
                plugins: {
                    legend: { display: false },
                    tooltip: {
                        callbacks: {
                            afterLabel: ctx => {
                                const item = cobLista[ctx.dataIndex];
                                if (!item) return '';
                                return [
                                    `Stock disponible: ${item.stockDisponible} uds (Mín: ${item.stockMinimo})`,
                                    `Consumo promedio: ${fmtDecimal.format(item.consumoPromedioDiario)} uds/día`,
                                    `Nivel: ${item.nivelRiesgoCobertura}`
                                ];
                            }
                        }
                    }
                },
                scales: {
                    x: { beginAtZero: true, title: { display: true, text: 'Días estimados de cobertura' } },
                    y: { grid: { display: false }, ticks: { font: { size: 11 } } }
                }
            }
        });

        // 4. Disponibilidad por Categoría y por Proveedor (Bodega Central Única)
        const dispCat = d.disponibilidadPorCategoria || [];
        toggleEmpty('d4-empty-categorias', dispCat.length === 0);

        renderChart('d4Categorias', 'd4-chart-categorias', {
            type: 'bar',
            data: {
                labels: dispCat.map(c => c.categoria),
                datasets: [
                    {
                        label: 'Sin existencias (0)',
                        data: dispCat.map(c => c.sinExistencias),
                        backgroundColor: '#c62828'
                    },
                    {
                        label: 'Bajo stock mínimo',
                        data: dispCat.map(c => c.bajoMinimo),
                        backgroundColor: '#ef6c00'
                    },
                    {
                        label: 'Stock adecuado',
                        data: dispCat.map(c => c.stockAdecuado),
                        backgroundColor: '#2e7d32'
                    },
                    {
                        label: 'Sobre mínimo · Baja rotación',
                        data: dispCat.map(c => c.bajaRotacion),
                        backgroundColor: '#546e7a'
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                interaction: { mode: 'index', intersect: false },
                plugins: { legend: { position: 'bottom' } },
                scales: {
                    x: { stacked: true, grid: { display: false } },
                    y: { stacked: true, beginAtZero: true, ticks: { precision: 0 } }
                }
            }
        });

        const tbodyProv = el('d4-tabla-proveedores');
        if (tbodyProv) {
            tbodyProv.replaceChildren();
            const provs = d.disponibilidadPorProveedor || [];
            if (!provs.length) {
                const tr = tbodyProv.insertRow();
                const td = tr.insertCell();
                td.colSpan = 6;
                td.className = 'an-empty-cell';
                td.textContent = 'Sin datos de proveedores para el filtro actual.';
            } else {
                for (const p of provs) {
                    const tr = tbodyProv.insertRow();
                    tr.insertCell().textContent = p.proveedor;
                    tr.insertCell().textContent = fmtNumero.format(p.productosAsociados);
                    const tdCrit = tr.insertCell();
                    tdCrit.className = p.productosCriticos > 0 ? 'an-neg' : '';
                    tdCrit.textContent = fmtNumero.format(p.productosCriticos);
                    tr.insertCell().textContent = fmtNumero.format(p.unidadesEnTransitoTotal);
                    tr.insertCell().textContent = fmtNumero.format(p.brechaAlcanzarMinimoTotal);
                    tr.insertCell().textContent = fmtMoneda.format(p.costoEstimadoReposicion);
                }
            }
        }

        // 5. Tendencia Histórica Reconstruida de Productos Críticos
        const tendCrit = d.tendenciaCriticos || [];
        toggleEmpty('d4-empty-tendencia', tendCrit.length === 0);

        renderChart('d4Tendencia', 'd4-chart-tendencia', {
            type: 'line',
            data: {
                labels: tendCrit.map(t => t.etiqueta),
                datasets: [
                    {
                        label: 'Total Críticos (≤ Stock Mínimo)',
                        data: tendCrit.map(t => t.totalCriticos),
                        borderColor: '#d81b60',
                        backgroundColor: '#d81b6022',
                        fill: true,
                        tension: 0.25,
                        pointRadius: 4
                    },
                    {
                        label: 'Sin Existencias (Stock = 0)',
                        data: tendCrit.map(t => t.sinExistencias),
                        borderColor: '#c62828',
                        backgroundColor: '#c62828',
                        borderDash: [5, 4],
                        tension: 0.25,
                        pointRadius: 4
                    },
                    {
                        label: 'Bajo Mínimo (1 a Mínimo)',
                        data: tendCrit.map(t => t.bajoStockMinimo),
                        borderColor: '#ef6c00',
                        backgroundColor: '#ef6c00',
                        tension: 0.25,
                        pointRadius: 4
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                interaction: { mode: 'index', intersect: false },
                plugins: { legend: { position: 'bottom' } },
                scales: {
                    x: { grid: { display: false } },
                    y: { beginAtZero: true, ticks: { precision: 0 } }
                }
            }
        });

        // 6. Tabla de Prioridad de Reposición
        d4PaginaActual = 1;
        renderizarTablaReposicionD4();
    }

    async function cargarDashboard4() {
        mostrarAvisoD4('');
        if (el('d4-loading')) el('d4-loading').textContent = 'Evaluando disponibilidad…';

        d4Controlador?.abort();
        const controller = new AbortController();
        d4Controlador = controller;

        try {
            const params = new URLSearchParams({
                diasHorizonteConsumo: el('d4-horizonte')?.value || '90'
            });

            const idCat = el('d4-categoria')?.value;
            if (idCat) params.set('idCategoria', idCat);

            const disp = el('d4-disponibilidad')?.value;
            if (disp && disp !== 'todos') params.set('estadoDisponibilidad', disp);

            const est = el('d4-estado')?.value;
            if (est !== '' && est !== undefined) params.set('estadoProducto', est);

            const idProv = el('d4-proveedor')?.value;
            if (idProv) params.set('idProveedor', idProv);

            const busq = el('d4-busqueda')?.value?.trim();
            if (busq) params.set('busqueda', busq);

            const resp = await fetch(`/api/dashboard/disponibilidad-reposicion?${params.toString()}`, {
                cache: 'no-store',
                credentials: 'same-origin',
                signal: controller.signal
            });

            if (resp.status === 401) {
                location.href = '/login.html';
                return;
            }

            const data = await resp.json().catch(() => null);
            if (!resp.ok) {
                throw new Error(data?.message || 'No fue posible consultar la disponibilidad y reposición.');
            }

            mostrarDatosDashboard4(data);
        } catch (err) {
            if (err.name === 'AbortError') return;
            mostrarAvisoD4(err.message);
            console.error(err);
        } finally {
            if (d4Controlador === controller) {
                if (el('d4-loading')) el('d4-loading').textContent = '';
                d4Controlador = null;
            }
        }
    }

    function inicializarDashboard4() {
        if (d4Inicializado) return;
        d4Inicializado = true;

        for (const id of ['d4-categoria', 'd4-disponibilidad', 'd4-estado', 'd4-proveedor', 'd4-horizonte']) {
            el(id)?.addEventListener('change', () => programarConsultaD4());
        }

        el('d4-busqueda')?.addEventListener('input', () => programarConsultaD4());

        el('d4-reset')?.addEventListener('click', () => {
            if (el('d4-categoria')) el('d4-categoria').value = '';
            if (el('d4-disponibilidad')) el('d4-disponibilidad').value = 'todos';
            if (el('d4-estado')) el('d4-estado').value = '1';
            if (el('d4-proveedor')) el('d4-proveedor').value = '';
            if (el('d4-horizonte')) el('d4-horizonte').value = '90';
            if (el('d4-busqueda')) el('d4-busqueda').value = '';
            programarConsultaD4();
        });

        for (const id of ['d4-tabla-prioridad', 'd4-tabla-orden']) {
            el(id)?.addEventListener('change', () => {
                d4PaginaActual = 1;
                renderizarTablaReposicionD4();
            });
        }

        el('d4-prev-page')?.addEventListener('click', () => {
            if (d4PaginaActual > 1) {
                d4PaginaActual--;
                renderizarTablaReposicionD4();
            }
        });

        el('d4-next-page')?.addEventListener('click', () => {
            d4PaginaActual++;
            renderizarTablaReposicionD4();
        });

        el('d4-form')?.addEventListener('submit', e => e.preventDefault());
    }

    // ========================================================================
    // UTILIDADES COMPARTIDAS DE LOS DASHBOARDS 5 Y 6
    // ========================================================================
    function configurarRangoFechas(idDesde, idHasta, diasAtras) {
        const hoy = new Date();
        const inicio = new Date(hoy);
        inicio.setDate(hoy.getDate() - (diasAtras - 1));

        const inputDesde = el(idDesde);
        const inputHasta = el(idHasta);
        if (!inputDesde || !inputHasta) return;

        const maxIso = fechaIsoLocal(hoy);
        inputDesde.max = maxIso;
        inputHasta.max = maxIso;
        inputDesde.value = fechaIsoLocal(inicio);
        inputHasta.value = maxIso;
    }

    function mostrarAviso(idAviso, mensaje) {
        const box = el(idAviso);
        if (!box) return;
        box.textContent = mensaje || '';
        box.style.display = mensaje ? 'block' : 'none';
    }

    function marcarRangoInvalido(idDesde, idHasta, invalido) {
        for (const id of [idDesde, idHasta]) {
            const input = el(id);
            if (!input) continue;
            if (invalido) input.setAttribute('aria-invalid', 'true');
            else input.removeAttribute('aria-invalid');
        }
    }

    function validarRango(idDesde, idHasta) {
        const desde = el(idDesde)?.value;
        const hasta = el(idHasta)?.value;
        if (!desde || !hasta) {
            return 'Selecciona la fecha inicial y la fecha final del período.';
        }
        if (desde > hasta) {
            return 'La fecha inicial es posterior a la fecha final. Corrige el rango cronológico para continuar.';
        }
        return '';
    }

    function setTexto(id, texto) {
        const nodo = el(id);
        if (nodo) nodo.textContent = texto;
    }

    function recortarTexto(texto, max) {
        const t = String(texto ?? '');
        return t.length > max ? `${t.slice(0, max)}…` : t;
    }

    function agregarFilaVacia(tbody, colSpan, texto) {
        const tr = tbody.insertRow();
        const td = tr.insertCell();
        td.colSpan = colSpan;
        td.className = 'an-empty-cell';
        td.textContent = texto;
    }

    function textoCategoriaSeleccionada(selectId) {
        const sel = el(selectId);
        if (!sel || !sel.value) return 'Todas las categorías';
        return sel.options[sel.selectedIndex]?.textContent || 'Todas las categorías';
    }

    function formatearFechaHora(valor) {
        const d = new Date(valor);
        if (Number.isNaN(d.getTime())) return String(valor ?? '');
        return d.toLocaleString('es-CR', {
            day: '2-digit',
            month: '2-digit',
            year: 'numeric',
            hour: '2-digit',
            minute: '2-digit'
        });
    }

    // ========================================================================
    // ESTADO Y LÓGICA DE DASHBOARD 5: ROTACIÓN Y CONSUMO (HU-06)
    // ========================================================================
    let d5Inicializado = false;
    let d5Controlador = null;
    let d5Timer = null;

    function programarConsultaD5() {
        clearTimeout(d5Timer);
        d5Timer = setTimeout(() => cargarDashboard5(), 160);
    }

    function renderizarRankingD5(clave, canvasId, emptyId, lista, extractor, etiqueta, color) {
        toggleEmpty(emptyId, lista.length === 0);

        renderChart(clave, canvasId, {
            type: 'bar',
            data: {
                labels: lista.map(x => `${recortarTexto(x.nombre, 24)} (${x.sku})`),
                datasets: [
                    {
                        label: etiqueta,
                        data: lista.map(extractor),
                        backgroundColor: color,
                        borderRadius: 5,
                        barThickness: 18
                    }
                ]
            },
            options: {
                indexAxis: 'y',
                responsive: true,
                maintainAspectRatio: false,
                plugins: {
                    legend: { display: false },
                    tooltip: {
                        callbacks: {
                            afterLabel: ctx => {
                                const item = lista[ctx.dataIndex];
                                if (!item) return '';
                                return [
                                    `Categoría: ${item.categoria}`,
                                    `Entradas: ${item.entradasUnidades} uds · Salidas: ${item.salidasUnidades} uds`,
                                    `Stock actual: ${item.stockActual} (Mín: ${item.stockMinimo})`
                                ];
                            }
                        }
                    }
                },
                scales: {
                    x: { beginAtZero: true, ticks: { precision: 0 } },
                    y: { grid: { display: false }, ticks: { font: { size: 11 } } }
                }
            }
        });
    }

    function mostrarDatosDashboard5(d) {
        const k = d.kpis || {};
        const f = d.filtroAplicado || {};

        poblarSelectCategorias('d5-categoria', d.filtrosDisponibles?.categorias || []);

        setTexto(
            'd5-aplicados',
            `Período: ${f.desde} al ${f.hasta} (${f.diasPeriodo} días)` +
            ` · Categoría: ${textoCategoriaSeleccionada('d5-categoria')}` +
            ` · ${num(k.productosActivos)} productos activos evaluados`
        );

        // KPIs
        setTexto('d5-kpi-valor', fmtMoneda.format(num(k.valorInventario)));
        setTexto('d5-kpi-valor-sub', 'Precio de venta × existencias actuales');

        setTexto('d5-kpi-activos', fmtNumero.format(num(k.productosActivos)));
        setTexto('d5-kpi-activos-sub', `${num(k.productosConMovimiento)} con movimiento en el período`);

        setTexto('d5-kpi-alertas', fmtNumero.format(num(k.alertasStockMinimo)));
        setTexto(
            'd5-kpi-alertas-sub',
            num(k.alertasStockMinimo) > 0
                ? `${num(k.productosSinStock)} sin existencias · detalle abajo`
                : 'Todo está por encima del stock mínimo'
        );

        setTexto('d5-kpi-consumo', `${fmtNumero.format(num(k.unidadesConsumo))} uds`);
        setTexto(
            'd5-kpi-consumo-sub',
            `Promedio ${fmtDecimal.format(num(k.consumoPromedioDiario))} uds/día · Entradas: ${fmtNumero.format(num(k.unidadesEntrada))} uds`
        );

        // Alertas de stock mínimo (primer vistazo)
        const alertas = d.alertas || [];
        const totalAlertas = num(k.alertasStockMinimo);
        setTexto(
            'd5-alertas-kicker',
            totalAlertas > 0
                ? `${totalAlertas} producto(s) en alerta · ordenados del menor stock al mayor`
                : 'Sin productos en alerta'
        );
        setTexto(
            'd5-alertas-nota',
            totalAlertas > alertas.length
                ? `Mostrando los ${alertas.length} más críticos de ${totalAlertas}. El listado completo está en la pestaña «Disponibilidad y Reposición».`
                : ''
        );

        const tbodyAlertas = el('d5-tabla-alertas');
        if (tbodyAlertas) {
            tbodyAlertas.replaceChildren();
            if (!alertas.length) {
                agregarFilaVacia(tbodyAlertas, 6, 'Sin alertas: todos los productos están por encima del stock mínimo.');
            } else {
                for (const a of alertas) {
                    const tr = tbodyAlertas.insertRow();

                    const tdProd = tr.insertCell();
                    tdProd.innerHTML = `<div class="an-prod-name">${escapeHtml(a.nombre)}</div>
                        <div class="an-prod-sku">${escapeHtml(a.sku)}</div>`;

                    tr.insertCell().textContent = a.categoria;

                    const tdStock = tr.insertCell();
                    tdStock.className = num(a.stockActual) <= 0 ? 'an-neg' : 'an-warn-text';
                    tdStock.textContent = fmtNumero.format(num(a.stockActual));

                    tr.insertCell().textContent = fmtNumero.format(num(a.stockMinimo));
                    tr.insertCell().textContent = fmtNumero.format(num(a.faltante));

                    const tdEstado = tr.insertCell();
                    const claseBadge = a.estadoCodigo === 'sin-stock' ? 'an-badge-p1' : 'an-badge-p2';
                    tdEstado.innerHTML = `<span class="an-badge ${claseBadge}">${escapeHtml(a.estado)}</span>`;
                }
            }
        }

        // Top 5 mayor rotación y menor movimiento
        renderizarRankingD5(
            'd5Rotacion', 'd5-chart-rotacion', 'd5-empty-rotacion',
            d.topRotacion || [], x => num(x.demandaUnidades),
            'Unidades de demanda real (venta + servicios)', '#d81b60'
        );

        renderizarRankingD5(
            'd5Menor', 'd5-chart-menor', 'd5-empty-menor',
            d.menorMovimiento || [], x => num(x.unidadesMovidas),
            'Unidades movidas (entradas + salidas)', '#546e7a'
        );

        // Consumo mensual
        const serie = d.consumoMensual || [];
        const hayMovs = serie.some(x => num(x.entradas) > 0 || num(x.salidas) > 0);
        toggleEmpty('d5-empty-consumo', !hayMovs);
        setTexto('d5-rango-consumo', `Entradas y salidas por mes, del ${f.desde} al ${f.hasta}`);

        renderChart('d5Consumo', 'd5-chart-consumo', {
            type: 'bar',
            data: {
                labels: serie.map(x => x.etiqueta),
                datasets: [
                    {
                        label: 'Entradas (uds)',
                        data: serie.map(x => num(x.entradas)),
                        backgroundColor: '#2e7d32',
                        borderRadius: 4
                    },
                    {
                        label: 'Salidas (uds)',
                        data: serie.map(x => num(x.salidas)),
                        backgroundColor: '#d81b60',
                        borderRadius: 4
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                interaction: { mode: 'index', intersect: false },
                plugins: {
                    legend: { position: 'bottom' },
                    tooltip: {
                        callbacks: {
                            afterBody: items => {
                                const mes = serie[items[0]?.dataIndex];
                                return mes
                                    ? `Demanda real (venta + servicios): ${fmtNumero.format(num(mes.salidasDemanda))} uds`
                                    : '';
                            }
                        }
                    }
                },
                scales: {
                    x: { grid: { display: false } },
                    y: { beginAtZero: true, ticks: { precision: 0 } }
                }
            }
        });

        // Productos sin movimiento
        const sinMov = d.sinMovimiento || [];
        const totalSinMov = num(d.sinMovimientoTotal);
        setTexto(
            'd5-sin-mov-kicker',
            totalSinMov > sinMov.length
                ? `Mostrando ${sinMov.length} de ${totalSinMov} productos activos sin entradas ni salidas en el período`
                : `${totalSinMov} producto(s) activo(s) sin entradas ni salidas en el período`
        );

        const tbodySinMov = el('d5-tabla-sin-mov');
        if (tbodySinMov) {
            tbodySinMov.replaceChildren();
            if (!sinMov.length) {
                agregarFilaVacia(tbodySinMov, 4, 'Todos los productos activos tuvieron movimiento en el período.');
            } else {
                for (const s of sinMov) {
                    const tr = tbodySinMov.insertRow();

                    const tdProd = tr.insertCell();
                    tdProd.innerHTML = `<div class="an-prod-name">${escapeHtml(s.nombre)}</div>
                        <div class="an-prod-sku">${escapeHtml(s.sku)}</div>`;

                    tr.insertCell().textContent = s.categoria;
                    tr.insertCell().textContent = fmtNumero.format(num(s.stockActual));

                    const tdUlt = tr.insertCell();
                    const diasTxt = s.diasSinMovimiento !== null && s.diasSinMovimiento !== undefined
                        ? `Hace ${s.diasSinMovimiento} d`
                        : 'Sin historial';
                    tdUlt.innerHTML = `${escapeHtml(formatearFechaCorta(s.ultimoMovimiento))}<div class="an-sub-cell">${diasTxt}</div>`;
                }
            }
        }
    }

    async function cargarDashboard5() {
        const error = validarRango('d5-desde', 'd5-hasta');
        if (error) {
            marcarRangoInvalido('d5-desde', 'd5-hasta', true);
            mostrarAviso('d5-warning', error);
            return;
        }

        marcarRangoInvalido('d5-desde', 'd5-hasta', false);
        mostrarAviso('d5-warning', '');
        setTexto('d5-loading', 'Actualizando indicadores…');

        d5Controlador?.abort();
        const controller = new AbortController();
        d5Controlador = controller;

        try {
            const params = new URLSearchParams({
                desde: el('d5-desde').value,
                hasta: el('d5-hasta').value
            });

            const idCat = el('d5-categoria')?.value;
            if (idCat) params.set('idCategoria', idCat);

            const resp = await fetch(`/api/dashboard/rotacion-consumo?${params.toString()}`, {
                cache: 'no-store',
                credentials: 'same-origin',
                signal: controller.signal
            });

            if (resp.status === 401) {
                location.href = '/login.html';
                return;
            }

            const data = await resp.json().catch(() => null);
            if (!resp.ok) {
                throw new Error(data?.message || 'No fue posible consultar la rotación y el consumo.');
            }

            mostrarDatosDashboard5(data);
        } catch (err) {
            if (err.name === 'AbortError') return;
            mostrarAviso('d5-warning', err.message);
            console.error(err);
        } finally {
            if (d5Controlador === controller) {
                setTexto('d5-loading', '');
                d5Controlador = null;
            }
        }
    }

    function inicializarDashboard5() {
        if (d5Inicializado) return;
        d5Inicializado = true;

        configurarRangoFechas('d5-desde', 'd5-hasta', 180);

        for (const id of ['d5-desde', 'd5-hasta', 'd5-categoria']) {
            el(id)?.addEventListener('change', () => programarConsultaD5());
        }

        document.querySelectorAll('.d5-quick-btn').forEach(btn => {
            btn.addEventListener('click', () => {
                configurarRangoFechas('d5-desde', 'd5-hasta', Number(btn.dataset.days) || 180);
                programarConsultaD5();
            });
        });

        el('d5-reset')?.addEventListener('click', () => {
            configurarRangoFechas('d5-desde', 'd5-hasta', 180);
            if (el('d5-categoria')) el('d5-categoria').value = '';
            programarConsultaD5();
        });

        el('d5-form')?.addEventListener('submit', e => e.preventDefault());
    }

    // ========================================================================
    // ESTADO Y LÓGICA DE DASHBOARD 6: REPORTES HISTÓRICOS (HU-07)
    // ========================================================================
    let d6Inicializado = false;
    let d6Controlador = null;
    let d6Cargado = false;
    let d6Consulta = null;
    let d6PaginaActual = 1;
    const d6TamanoPagina = 15;

    const d6EtiquetasTipo = {
        'entradas-salidas': 'Entradas y salidas',
        entrada: 'Solo entradas',
        salida: 'Solo salidas',
        ajuste: 'Solo ajustes de conteo',
        todos: 'Todos los movimientos'
    };

    function mostrarDatosDashboard6(d) {
        const k = d.kpis || {};
        const f = d.filtroAplicado || {};
        const pag = d.paginacion || {};
        const items = d.items || [];

        setTexto(
            'd6-aplicados',
            `Período: ${f.desde} al ${f.hasta} · Tipo: ${d6EtiquetasTipo[f.tipoMovimiento] || f.tipoMovimiento}` +
            ` · ${fmtNumero.format(num(k.totalRegistros))} registro(s) encontrados`
        );

        setTexto('d6-kpi-registros', fmtNumero.format(num(k.totalRegistros)));
        const partes = [
            `${num(k.transaccionesEntrada)} entradas`,
            `${num(k.transaccionesSalida)} salidas`
        ];
        if (num(k.transaccionesAjuste) > 0) partes.push(`${num(k.transaccionesAjuste)} ajustes`);
        setTexto('d6-kpi-registros-sub', partes.join(' · '));

        setTexto('d6-kpi-entradas', fmtNumero.format(num(k.unidadesEntrada)));
        setTexto('d6-kpi-entradas-sub', `${num(k.transaccionesEntrada)} registros de entrada`);

        setTexto('d6-kpi-salidas', fmtNumero.format(num(k.unidadesSalida)));
        setTexto('d6-kpi-salidas-sub', `${num(k.transaccionesSalida)} registros de salida`);

        const neto = num(k.movimientoNeto);
        setTexto('d6-kpi-neto', `${neto > 0 ? '+' : ''}${fmtNumero.format(neto)}`);
        const aju = num(k.ajusteNeto);
        setTexto('d6-kpi-neto-sub', `Ajustes netos: ${aju > 0 ? '+' : ''}${fmtNumero.format(aju)} uds`);

        const tbody = el('d6-tabla');
        if (tbody) {
            tbody.replaceChildren();
            if (!items.length) {
                agregarFilaVacia(tbody, 6, 'No se encontraron movimientos en el rango seleccionado.');
            } else {
                for (const m of items) {
                    const tr = tbody.insertRow();

                    tr.insertCell().textContent = formatearFechaHora(m.fecha);

                    const tdProd = tr.insertCell();
                    tdProd.innerHTML = `<div class="an-prod-name">${escapeHtml(m.producto)}</div>
                        <div class="an-prod-sku">${escapeHtml(m.sku)}</div>`;

                    const tdTipo = tr.insertCell();
                    const claseTipo =
                        m.tipo === 'Entrada' ? 'an-badge-ok' :
                        m.tipo === 'Salida' ? 'an-badge-abc-a' : 'an-badge-warn';
                    tdTipo.innerHTML = `<span class="an-badge ${claseTipo}">${escapeHtml(m.tipo)}</span>`;

                    const cant = num(m.cantidad);
                    const tdCant = tr.insertCell();
                    tdCant.className = cant > 0 ? 'an-pos' : cant < 0 ? 'an-neg' : '';
                    tdCant.textContent = `${cant > 0 ? '+' : ''}${fmtNumero.format(cant)}`;

                    tr.insertCell().textContent = m.motivo;
                    tr.insertCell().textContent = m.responsable;
                }
            }
        }

        d6PaginaActual = num(pag.pagina) || 1;
        setTexto(
            'd6-paginacion-info',
            `Mostrando ${num(pag.desdeRegistro)}–${num(pag.hastaRegistro)} de ${num(pag.totalRegistros)} registros (Página ${d6PaginaActual} de ${num(pag.totalPaginas) || 1})`
        );
        if (el('d6-prev-page')) el('d6-prev-page').disabled = d6PaginaActual <= 1;
        if (el('d6-next-page')) el('d6-next-page').disabled = d6PaginaActual >= (num(pag.totalPaginas) || 1);
    }

    async function cargarDashboard6(pagina = 1, usarConsultaGuardada = false) {
        let consulta;

        if (usarConsultaGuardada && d6Consulta) {
            consulta = d6Consulta;
        } else {
            // HU-07, criterio 2: si el rango es inconsistente se bloquea la búsqueda.
            const error = validarRango('d6-desde', 'd6-hasta');
            if (error) {
                marcarRangoInvalido('d6-desde', 'd6-hasta', true);
                mostrarAviso('d6-warning', error);
                return;
            }
            consulta = {
                desde: el('d6-desde').value,
                hasta: el('d6-hasta').value,
                tipo: el('d6-tipo')?.value || 'entradas-salidas'
            };
        }

        marcarRangoInvalido('d6-desde', 'd6-hasta', false);
        mostrarAviso('d6-warning', '');
        setTexto('d6-loading', 'Generando reporte…');
        if (el('d6-generar')) el('d6-generar').disabled = true;

        d6Controlador?.abort();
        const controller = new AbortController();
        d6Controlador = controller;

        try {
            const params = new URLSearchParams({
                desde: consulta.desde,
                hasta: consulta.hasta,
                tipoMovimiento: consulta.tipo,
                pagina: String(pagina),
                tamanoPagina: String(d6TamanoPagina)
            });

            const resp = await fetch(`/api/dashboard/reporte-historico?${params.toString()}`, {
                cache: 'no-store',
                credentials: 'same-origin',
                signal: controller.signal
            });

            if (resp.status === 401) {
                location.href = '/login.html';
                return;
            }

            const data = await resp.json().catch(() => null);
            if (!resp.ok) {
                throw new Error(data?.message || 'No fue posible generar el reporte histórico.');
            }

            d6Consulta = consulta;
            d6Cargado = true;
            mostrarDatosDashboard6(data);
        } catch (err) {
            if (err.name === 'AbortError') return;
            mostrarAviso('d6-warning', err.message);
            console.error(err);
        } finally {
            if (d6Controlador === controller) {
                setTexto('d6-loading', '');
                if (el('d6-generar')) el('d6-generar').disabled = false;
                d6Controlador = null;
            }
        }
    }

    async function exportarCsvD6() {
        const error = validarRango('d6-desde', 'd6-hasta');
        if (error) {
            marcarRangoInvalido('d6-desde', 'd6-hasta', true);
            mostrarAviso('d6-warning', error);
            return;
        }

        marcarRangoInvalido('d6-desde', 'd6-hasta', false);
        mostrarAviso('d6-warning', '');

        const desde = el('d6-desde').value;
        const hasta = el('d6-hasta').value;
        const boton = el('d6-exportar');
        if (boton) boton.disabled = true;
        setTexto('d6-loading', 'Preparando archivo CSV…');

        try {
            const params = new URLSearchParams({
                desde,
                hasta,
                tipoMovimiento: el('d6-tipo')?.value || 'entradas-salidas'
            });

            const resp = await fetch(`/api/dashboard/reporte-historico/exportar?${params.toString()}`, {
                cache: 'no-store',
                credentials: 'same-origin'
            });

            if (resp.status === 401) {
                location.href = '/login.html';
                return;
            }

            if (!resp.ok) {
                const data = await resp.json().catch(() => null);
                throw new Error(data?.message || 'No fue posible exportar el reporte.');
            }

            const blob = await resp.blob();
            const disposicion = resp.headers.get('Content-Disposition') || '';
            const coincidencia = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposicion);
            const nombre = coincidencia ? coincidencia[1] : `reporte_movimientos_${desde}_${hasta}.csv`;

            const url = URL.createObjectURL(blob);
            const enlace = document.createElement('a');
            enlace.href = url;
            enlace.download = nombre;
            document.body.appendChild(enlace);
            enlace.click();
            enlace.remove();
            setTimeout(() => URL.revokeObjectURL(url), 1000);
        } catch (err) {
            mostrarAviso('d6-warning', err.message);
            console.error(err);
        } finally {
            setTexto('d6-loading', '');
            if (boton) boton.disabled = false;
        }
    }

    function inicializarDashboard6() {
        if (d6Inicializado) return;
        d6Inicializado = true;

        configurarRangoFechas('d6-desde', 'd6-hasta', 30);

        el('d6-form')?.addEventListener('submit', e => {
            e.preventDefault();
            cargarDashboard6(1);
        });

        el('d6-exportar')?.addEventListener('click', () => exportarCsvD6());

        el('d6-prev-page')?.addEventListener('click', () => {
            if (d6PaginaActual > 1) cargarDashboard6(d6PaginaActual - 1, true);
        });

        el('d6-next-page')?.addEventListener('click', () => {
            cargarDashboard6(d6PaginaActual + 1, true);
        });

        for (const id of ['d6-desde', 'd6-hasta']) {
            el(id)?.addEventListener('change', () => {
                marcarRangoInvalido('d6-desde', 'd6-hasta', false);
                mostrarAviso('d6-warning', '');
            });
        }
    }

    function escapeHtml(str) {
        return String(str ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    // Exponer API global para integración con pestañas de dashboard_FUNCIONAL.html
    window.SIGIPPAnalitica = {
        activarDashboard3: function () {
            inicializarDashboard3();
            programarConsultaD3();
        },
        activarDashboard4: function () {
            inicializarDashboard4();
            programarConsultaD4();
        },
        activarDashboard5: function () {
            inicializarDashboard5();
            programarConsultaD5();
        },
        activarDashboard6: function () {
            inicializarDashboard6();
            if (!d6Cargado) cargarDashboard6(1);
        }
    };
})();
