-- Sincroniza la inspección de AVIANCA con el oficio vigente ya firmado para Edgar Gallo.
-- Devuelve la fila corregida. Una segunda ejecución no modifica filas.
BEGIN;

UPDATE public.aocr_tbinspeccion i
SET codigo_inspector = d.inspector_id,
    inspector_principal_cedula = d.inspector_cedula,
    inspector_principal_nombre = d.inspector_nombre,
    inspector_principal_tipo = s.tecnico_responsable_tipo,
    inspector_apoyo_cedula = d.inspector_apoyo_cedula,
    inspector_apoyo_nombre = d.inspector_apoyo_nombre,
    inspector_apoyo_tipo = s.inspector_apoyo_tipo,
    updated_at = NOW()
FROM public.aocr_tbdesignacion_inspector d
JOIN public.aocr_tbsolicitud s ON s.codigo_solicitud = d.solicitud_id
JOIN public.aocr_revision_documental_coordinador r ON r.solicitud_id = s.codigo_solicitud
WHERE s.numero_solicitud = 'DGAC-GOP-2026-AOCR001'
  AND s.estado = 'DESIGNACION_FIRMADA_DIRCAV'
  AND i.codigo_solicitud = s.codigo_solicitud
  AND (d.inspeccion_id IS NULL OR i.codigo_inspeccion = d.inspeccion_id)
  AND d.estacion_id IS NULL AND d.vigente AND d.firmado
  AND d.inspector_id = 91 AND s.codigo_tecnico = d.inspector_id
  AND d.fecha_firma IS NOT NULL AND NULLIF(TRIM(d.ruta_documento_firmado), '') IS NOT NULL
  AND r.activo AND r.estado = 'ACEPTADA_POR_DCAV' AND r.inspector_confirmado_id = d.inspector_id
  AND r.fecha_habilitacion_lv IS NOT NULL AND r.fecha_habilitacion_informe IS NOT NULL
  AND i.codigo_inspector IS DISTINCT FROM d.inspector_id
RETURNING i.codigo_solicitud, i.codigo_inspeccion, i.codigo_inspector;

COMMIT;
