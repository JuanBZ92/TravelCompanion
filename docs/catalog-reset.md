# Administración del catálogo

Los lugares se mantienen exclusivamente en Yuku. Consultar [la guía de lugares y datos de viaje](yuku-catalog.md) para publicar o retirar una ficha, configurar la conexión del servicio y verificar el acceso.

El comando de restablecimiento desde Excel se retiró. La herramienta `TravelCompanion.CatalogAdmin` conserva `--refresh-premium-demo` y `--create-feature-demo` para viajes de demostración. Ambas acciones requieren `CATALOG_DATABASE_URL` para la base de viajes y `ConnectionStrings__YukuPlaces` para leer los lugares de Yuku. Ejecutarlas únicamente en el entorno de demostración previsto.
