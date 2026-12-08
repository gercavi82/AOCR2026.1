BEGIN;

-- Compatibilidad con instalaciones que aún conservan la tabla original de subsanación.
ALTER TABLE public.aocr_tbdocumento_subsanacion
    ALTER COLUMN codigo_subsanacion DROP NOT NULL,
    ADD COLUMN IF NOT EXISTS codigo_no_conformidad integer,
    ADD COLUMN IF NOT EXISTS codigo_documento_origen integer,
    ADD COLUMN IF NOT EXISTS codigo_documento_nueva_version integer,
    ADD COLUMN IF NOT EXISTS version_anterior integer,
    ADD COLUMN IF NOT EXISTS version_nueva integer,
    ADD COLUMN IF NOT EXISTS observacion_origen varchar(2000),
    ADD COLUMN IF NOT EXISTS hash_sha256 varchar(64),
    ADD COLUMN IF NOT EXISTS correlation_id varchar(100),
    ADD COLUMN IF NOT EXISTS decision_inspector varchar(40),
    ADD COLUMN IF NOT EXISTS comentario_inspector varchar(2000),
    ADD COLUMN IF NOT EXISTS codigo_usuario_revision integer,
    ADD COLUMN IF NOT EXISTS fecha_revision timestamp without time zone;

DO $$
DECLARE
    tabla regclass := 'public.aocr_tbdocumento_subsanacion'::regclass;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = tabla AND conname = 'fk_docsub_nc_gate2') THEN
        ALTER TABLE public.aocr_tbdocumento_subsanacion ADD CONSTRAINT fk_docsub_nc_gate2
            FOREIGN KEY (codigo_no_conformidad) REFERENCES public.aocr_tbnoconformidad(codigo_no_conformidad) ON DELETE RESTRICT;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = tabla AND conname = 'fk_docsub_origen_gate2') THEN
        ALTER TABLE public.aocr_tbdocumento_subsanacion ADD CONSTRAINT fk_docsub_origen_gate2
            FOREIGN KEY (codigo_documento_origen) REFERENCES public.aocr_tbdocumento(codigo_documento) ON DELETE RESTRICT;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = tabla AND conname = 'fk_docsub_nueva_gate2') THEN
        ALTER TABLE public.aocr_tbdocumento_subsanacion ADD CONSTRAINT fk_docsub_nueva_gate2
            FOREIGN KEY (codigo_documento_nueva_version) REFERENCES public.aocr_tbdocumento(codigo_documento) ON DELETE RESTRICT;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = tabla AND conname = 'fk_docsub_revisor_gate3') THEN
        ALTER TABLE public.aocr_tbdocumento_subsanacion ADD CONSTRAINT fk_docsub_revisor_gate3
            FOREIGN KEY (codigo_usuario_revision) REFERENCES public.usuario(idusuario) ON DELETE RESTRICT;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = tabla AND conname = 'chk_docsub_decision_gate3') THEN
        ALTER TABLE public.aocr_tbdocumento_subsanacion ADD CONSTRAINT chk_docsub_decision_gate3
            CHECK (decision_inspector IS NULL OR decision_inspector IN ('ACEPTADO_SUBSANACION', 'RECHAZADO_SUBSANACION'));
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = tabla AND conname = 'chk_docsub_rechazo_comentario_gate3') THEN
        ALTER TABLE public.aocr_tbdocumento_subsanacion ADD CONSTRAINT chk_docsub_rechazo_comentario_gate3
            CHECK (decision_inspector <> 'RECHAZADO_SUBSANACION' OR NULLIF(TRIM(comentario_inspector), '') IS NOT NULL);
    END IF;
END
$$;

ALTER TABLE public.aocr_tbdocumento_subsanacion DROP CONSTRAINT IF EXISTS chk_docsub_fuente_gate2;
ALTER TABLE public.aocr_tbdocumento_subsanacion ADD CONSTRAINT chk_docsub_fuente_gate2 CHECK (
    CASE WHEN tipo_documento = 'EVIDENCIA_NC' THEN
        codigo_subsanacion IS NULL AND codigo_no_conformidad IS NOT NULL
        AND codigo_documento_origen IS NULL AND codigo_documento_nueva_version IS NULL
        AND version_nueva IS NOT NULL AND version_nueva > 0
        AND hash_sha256 IS NOT NULL AND hash_sha256 ~ '^[0-9a-f]{64}$'
    ELSE
        codigo_subsanacion IS NOT NULL OR (
            codigo_no_conformidad IS NOT NULL AND codigo_documento_origen IS NOT NULL
            AND codigo_documento_nueva_version IS NOT NULL AND version_anterior > 0
            AND version_nueva = version_anterior + 1 AND hash_sha256 ~ '^[0-9a-f]{64}$')
    END
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_docsub_nueva_gate2
    ON public.aocr_tbdocumento_subsanacion(codigo_documento_nueva_version)
    WHERE codigo_documento_nueva_version IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_docsub_nc_gate2
    ON public.aocr_tbdocumento_subsanacion(codigo_no_conformidad, fecha_carga DESC)
    WHERE codigo_no_conformidad IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_docsub_revision_gate3
    ON public.aocr_tbdocumento_subsanacion(codigo_no_conformidad, decision_inspector, fecha_revision DESC)
    WHERE codigo_no_conformidad IS NOT NULL;

COMMIT;
