# SIGIPP

## Inventario y abastecimiento

- El catálogo administra datos del producto y stock mínimo; las existencias se modifican mediante entradas, salidas o ajustes.
- Los ajustes se registran desde **Conteo / Ajuste** y requieren `Inventory.Adjust`. Por defecto lo tienen Administrador, Encargado de Bodega y Supervisor de Inventario.
- Compras y proveedores están en **Compras y proveedores** y requieren `Inventory.PurchasesManage`. Por defecto lo tienen Administrador, Encargado de Bodega y Compras.
- Crear una orden no afecta las existencias. El costo unitario de cada nueva línea se toma del precio actual del producto en el catálogo y el servidor lo vuelve a consultar al guardar. Cada recepción parcial o completa incrementa solo las unidades efectivamente recibidas y genera movimientos de entrada; las órdenes ya creadas conservan su costo histórico.
- Al iniciar, la aplicación crea de forma idempotente las tablas de órdenes de compra que falten y agrega los permisos nuevos al catálogo. Antes de actualizar una base con datos, conserva un respaldo.

El costo guardado en cada línea conserva una captura del precio del catálogo vigente al crear la orden; no modifica el costo estimado por margen usado por Finanzas ni calcula un costo promedio de inventario.

## Publicar en Vercel

El proyecto incluye un `Dockerfile` para desplegar la aplicacion ASP.NET Core usando el Container Runtime de Vercel. Importa este repositorio en Vercel; no se necesita configurar un comando de build personalizado.

La aplicacion requiere una base de datos SQL Server accesible desde internet. La cadena local de `appsettings.json` no funcionara en Vercel. Configura `ConnectionStrings__DefaultConnection` en **Project Settings > Environment Variables** con la cadena de conexion de Azure SQL u otro SQL Server publico. Al iniciar, la aplicacion crea las tablas que falten, pero no copia usuarios ni datos de la computadora local: exporta e importa la base de datos, o carga los datos de demostracion antes de compartir el enlace.

Usa solo una base de datos y cuentas de demostracion. No guardes cadenas de conexion ni contrasenas en el repositorio; Vercel Hobby tiene limites de uso y el Container Runtime esta en beta.