-- Regulariza la solicitud COPA #2 usando la devolución existente del documento 18.
-- No modifica decisiones documentales ni habilita fases posteriores.
BEGIN;
DO $$
DECLARE
    estado_anterior text;
    motivo text;
BEGIN
    SELECT estado INTO estado_anterior
    FROM public.aocr_tbsolicitud
    WHERE codigo_solicitud = 2 AND codigo_usuario = 99 AND deleted_at IS NULL
    FOR UPDATE;
    IF estado_anterior = 'Observada' THEN RETURN; END IF;
    IF estado_anterior IS DISTINCT FROM 'En Inspeccion' THEN
        RAISE EXCEPTION 'Estado inesperado; no se realiza regularización: %', estado_anterior;
    END IF;
    SELECT observaciones INTO motivo
    FROM public.aocr_tbdocumento
    WHERE codigo_documento = 18 AND codigo_solicitud = 2
      AND estado = 'DEVUELTO_INSPECTOR' AND validado = FALSE
      AND NULLIF(trim(observaciones), '') IS NOT NULL
    FOR UPDATE;
    IF motivo IS NULL THEN
        RAISE EXCEPTION 'No existe la devolución documental que respalda la regularización';
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM public.aocr_tbrevision_documental
        WHERE codigo_solicitud = 2 AND codigo_documento = 18
          AND codigo_usuario_revisor = 92 AND decision = 'DEVUELTO'
          AND observacion = motivo
    ) THEN
        RAISE EXCEPTION 'No se encuentra la decisión de devolución del Inspector';
    END IF;
    UPDATE public.aocr_tbsolicitud
    SET estado = 'Observada',
        observaciones = 'Documento 18 devuelto por Inspector. Motivo: ' || motivo,
        updated_at = NOW(), updated_by = 'regularizacion_devolucion_copa_20261126'
    WHERE codigo_solicitud = 2;
    INSERT INTO public.aocr_tbhistorial_documental
        (codigo_solicitud, codigo_documento, evento, detalle, codigo_usuario,
         fecha_evento, created_at, created_by)
    VALUES
        (2, 18, 'REGULARIZACION_DEVOLUCION_RT',
         'Se sincroniza la solicitud de ' || estado_anterior ||
         ' a Observada por devolución ya registrada por el Inspector. Motivo: ' || motivo,
         NULL, NOW(), NOW(), 'regularizacion_devolucion_copa_20261126');
END $$;
COMMIT;
