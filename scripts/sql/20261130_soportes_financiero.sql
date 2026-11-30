-- Archivos emitidos y cargados por Financiero. No reemplazan el respaldo del RT.
CREATE TABLE IF NOT EXISTS public.aocr_or_soporte_financiero (
    id BIGSERIAL PRIMARY KEY,
    orden_id INTEGER NOT NULL REFERENCES public.aocr_or_orden(id),
    tipo TEXT NOT NULL CHECK (tipo IN ('FACTURA', 'COMPROBANTE_DE')),
    ruta TEXT NOT NULL,
    nombre_original TEXT NOT NULL,
    hash_sha256 TEXT NOT NULL,
    usuario_id INTEGER NOT NULL,
    fecha_carga TIMESTAMP WITHOUT TIME ZONE NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_aocr_soporte_financiero_orden
    ON public.aocr_or_soporte_financiero(orden_id, tipo, id DESC);
