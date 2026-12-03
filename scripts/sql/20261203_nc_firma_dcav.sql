BEGIN;

ALTER TABLE public.aocr_tbnoconformidad
    ADD COLUMN IF NOT EXISTS ruta_pdf_firmado_dcav varchar(500),
    ADD COLUMN IF NOT EXISTS fecha_firma_dcav timestamp without time zone,
    ADD COLUMN IF NOT EXISTS usuario_firma_dcav integer;

COMMIT;
