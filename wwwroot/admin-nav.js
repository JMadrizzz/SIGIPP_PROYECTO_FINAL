(() => {
    const permisosPorRuta = {
        '/Dashboard': 'Dashboard.View',
        '/dashboard_FUNCIONAL.html': 'Dashboard.View',
        '/productos.html': 'Products.View',
        '/producto-formulario.html': 'Products.Manage',
        '/11_Finanzas.html': 'Finance.View',
        '/05_Inventario_Movimientos.html': 'Movements.View',
        '/06_Inventario_Entrada.html': 'Inventory.Entry',
        '/07_Inventario_Salida.html': 'Inventory.Exit',
        '/08_Inventario_Ajustes.html': 'Inventory.Adjust',
        '/12_Abastecimiento.html': 'Inventory.PurchasesManage',
        '/09_Usuarios.html': 'Users.Manage',
        '/09_Roles.html': 'Roles.Manage',
        '/10_Bitacora.html': 'Audit.View'
    };
    const mensajesNoAutorizado = 'No está autorizado para realizar esta acción.';
    const originalFetch = window.fetch.bind(window);
    let ultimoAviso = 0;

    function avisarNoAutorizado(mensaje = mensajesNoAutorizado) {
        const ahora = Date.now();
        if (ahora - ultimoAviso < 1200) return;
        ultimoAviso = ahora;
        let aviso = document.getElementById('sigippAccessNotice');
        if (!aviso) {
            const style = document.createElement('style');
            style.textContent = `
                .sigipp-notice{position:fixed;top:18px;right:18px;z-index:3000;display:flex;align-items:flex-start;gap:10px;max-width:min(360px,calc(100vw - 36px));padding:12px 14px;border:1px solid #ef9a9a;border-left:4px solid #c62828;border-radius:7px;background:#fff;color:#7f0000;box-shadow:0 4px 14px rgba(0,0,0,.12);font:13px/1.45 Roboto,'Segoe UI',sans-serif;opacity:0;transform:translateY(-6px);transition:opacity .18s ease,transform .18s ease}
                .sigipp-notice.sigipp-notice-visible{opacity:1;transform:translateY(0)}
                .sigipp-notice i{margin-top:2px;color:#c62828}
                .sigipp-notice button{margin-left:auto;padding:0 2px;border:0;background:transparent;color:inherit;font-size:17px;line-height:1;cursor:pointer}
            `;
            document.head.append(style);
            aviso = document.createElement('div');
            aviso.id = 'sigippAccessNotice';
            aviso.className = 'sigipp-notice';
            aviso.setAttribute('role', 'alert');
            aviso.setAttribute('aria-live', 'assertive');
            aviso.innerHTML = '<i class="fas fa-circle-exclamation" aria-hidden="true"></i><span></span><button type="button" aria-label="Cerrar">&times;</button>';
            aviso.querySelector('button').addEventListener('click', () => aviso.classList.remove('sigipp-notice-visible'));
            document.body.append(aviso);
        }
        aviso.querySelector('span').textContent = mensaje;
        aviso.classList.add('sigipp-notice-visible');
        window.clearTimeout(aviso.hideTimer);
        aviso.hideTimer = window.setTimeout(() => aviso.classList.remove('sigipp-notice-visible'), 4200);
    }

    window.fetch = async (...args) => {
        const response = await originalFetch(...args);
        if (response.status === 403) {
            const body = await response.clone().json().catch(() => null);
            avisarNoAutorizado(body?.message || mensajesNoAutorizado);
        }
        return response;
    };

    function aplicarPermisos(usuario) {
        const rol = usuario.rol;
        const permisos = new Set(usuario.permisos || []);
        const rutaActual = window.location.pathname;
        const permisoPagina = permisosPorRuta[rutaActual];

        document.body.dataset.userRole = rol;
        document.body.dataset.userPermissions = JSON.stringify([...permisos]);
        document.body.dataset.canManageProducts = String(permisos.has('Products.Manage'));

        document.querySelectorAll('.sidebar-nav').forEach(nav => {
            const submenu = nav.querySelector('.sidebar-submenu');
            if (!submenu) return;
            const enlaces = [
                ['Inventory.Adjust', '/08_Inventario_Ajustes.html', 'Ajustes y conteos', 'fa-scale-balanced'],
                ['Inventory.PurchasesManage', '/12_Abastecimiento.html', 'Compras y proveedores', 'fa-truck-ramp-box']
            ];
            enlaces.forEach(([permiso, href, texto, icono]) => {
                if (!permisos.has(permiso) || nav.querySelector(`a[href="${href}"]`)) return;
                const enlace = document.createElement('a');
                enlace.href = href;
                enlace.className = 'sidebar-item';
                if (href === rutaActual) enlace.classList.add('active');
                enlace.innerHTML = `<i class="fas ${icono}"></i> ${texto}`;
                submenu.insertAdjacentElement('afterend', enlace);
            });
        });

        if (permisos.has('Finance.View')) {
            document.querySelectorAll('.sidebar-nav').forEach(nav => {
                if (nav.querySelector('a[href="/11_Finanzas.html"]')) return;

                const etiqueta = document.createElement('div');
                etiqueta.className = 'sidebar-section-label';
                etiqueta.textContent = 'Análisis';
                const enlace = document.createElement('a');
                enlace.href = '/11_Finanzas.html';
                enlace.className = 'sidebar-item';
                enlace.innerHTML = '<i class="fas fa-chart-pie"></i> Finanzas';

                const administracion = [...nav.children].find(elemento =>
                    elemento.classList.contains('sidebar-section-label') &&
                    elemento.textContent.trim() === 'Administración'
                );
                nav.insertBefore(etiqueta, administracion || null);
                nav.insertBefore(enlace, administracion || null);
            });
        }

        document.querySelectorAll('a[href]').forEach(enlace => {
            const href = new URL(enlace.href, window.location.origin);
            const permisoEnlace = permisosPorRuta[href.pathname];
            if (permisoEnlace) enlace.hidden = !permisos.has(permisoEnlace);
        });

        if (permisoPagina && !permisos.has(permisoPagina)) {
            avisarNoAutorizado();
            const destino = [
                ['/Dashboard', 'Dashboard.View'],
                ['/productos.html', 'Products.View'],
                ['/05_Inventario_Movimientos.html', 'Movements.View']
            ].find(([, code]) => permisos.has(code))?.[0] || '/login.html';
            window.setTimeout(() => window.location.replace(destino), 1800);
            return;
        }

        document.dispatchEvent(new CustomEvent('sigipp:access-ready', { detail: { rol, permisos: [...permisos] } }));
    }

    originalFetch('/api/auth/user')
        .then(async response => {
            if (response.status === 401) {
                window.location.assign('/login.html');
                return null;
            }
            if (!response.ok) throw new Error('No fue posible verificar los permisos de acceso.');
            return response.json();
        })
        .then(usuario => {
            if (!usuario) return;
            if (document.readyState === 'loading')
                document.addEventListener('DOMContentLoaded', () => aplicarPermisos(usuario), { once: true });
            else
                aplicarPermisos(usuario);
        })
        .catch(error => {
            console.error('No fue posible validar el rol del usuario.', error);
        });
})();
