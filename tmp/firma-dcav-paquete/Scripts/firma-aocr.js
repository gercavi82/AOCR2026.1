(function () {
    'use strict';
    var envioCoordinadorEnProceso = false;

    function qs(selector, root) {
        return (root || document).querySelector(selector);
    }

    function setBusy(form, busy) {
        if (!form) {
            return;
        }

        form.classList.toggle('firma-aocr-is-loading', !!busy);
        Array.prototype.forEach.call(form.querySelectorAll('button, input'), function (el) {
            if (el && el.type === 'hidden') {
                return;
            }
            el.disabled = !!busy;
        });
    }

    function escapeHtml(value) {
        return String(value == null ? '' : value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    function showResult(message, ok, data, target) {
        var host = (typeof target === 'string' ? qs(target) : target) || qs('#firmaAocrResultado');
        if (!host) {
            return;
        }

        var html = '<div class="firma-aocr__result ' + (ok ? 'is-success' : '') + '">';
        html += '<strong>' + escapeHtml(message || (ok ? 'Operacion completada.' : 'No se pudo completar la accion.')) + '</strong>';
        if (data && data.rutaFirmada) {
            html += '<span>Ruta: ' + escapeHtml(data.rutaFirmada) + '</span>';
        }
        if (data && data.hash) {
            html += '<span>Hash: ' + escapeHtml(data.hash) + '</span>';
        }
        if (data && data.bytes) {
            html += '<span>Tamano: ' + escapeHtml(data.bytes) + ' bytes</span>';
        }
        if (data && data.estadoAocr) {
            html += '<span>Estado AOCR: ' + escapeHtml(data.estadoAocr) + '</span>';
        }
        if (data && data.camposFaltantes && data.camposFaltantes.length) {
            html += '<span>Faltan: ' + escapeHtml(data.camposFaltantes.join(', ')) + '</span>';
        }
        if (data && data.urlDescarga) {
            html += '<a class="firma-aocr__btn firma-aocr__btn--success" href="' + escapeHtml(data.urlDescarga) + '">Descargar firmado</a>';
        }
        html += '</div>';
        host.innerHTML = html;
        return host;
    }

    function tokenFrom(form) {
        var token = qs('input[name="__RequestVerificationToken"]', form) || qs('input[name="__RequestVerificationToken"]');
        return token ? token.value : '';
    }

    function parseJson(response) {
        return response.text().then(function (text) {
            var payload = {};
            if (text) {
                try {
                    payload = JSON.parse(text);
                } catch (e) {
                    payload = { ok: false, message: text };
                }
            }

            if (!response.ok || payload.ok === false) {
                throw payload;
            }

            return payload;
        });
    }

    function installGenerate() {
        var forms = document.querySelectorAll('[data-generar-documento], #frmGenerarPdf');
        if (!forms || !forms.length) {
            return;
        }

        Array.prototype.forEach.call(forms, function (form) {
            form.addEventListener('submit', function (event) {
            event.preventDefault();
            if (envioCoordinadorEnProceso || form.classList.contains('firma-aocr-is-loading')) {
                return;
            }

            var page = qs('.firma-aocr');
            var url = form.getAttribute('action') || (page ? page.getAttribute('data-generar-url') : '');
            var solicitud = page ? page.getAttribute('data-solicitud-id') : '';
            var body = new FormData(form);
            if (!body.get('solicitudId') && solicitud) {
                body.append('solicitudId', solicitud);
            }

            setBusy(form, true);
            showResult('Generando PDF oficial AOCR...', true);

            fetch(url, {
                method: 'POST',
                body: body,
                credentials: 'same-origin',
                headers: {
                    'X-Requested-With': 'XMLHttpRequest',
                    'RequestVerificationToken': tokenFrom(form)
                }
            })
                .then(parseJson)
                .then(function (payload) {
                    showResult(payload.message || 'PDF oficial AOCR generado correctamente.', true, payload.data);
                    window.setTimeout(function () { window.location.reload(); }, 650);
                })
                .catch(function (payload) {
                    showResult(payload && payload.message ? payload.message : 'No se pudo generar el PDF oficial AOCR.', false);
                })
                .then(function () {
                    setBusy(form, false);
                });
            });
        });
    }

    function installSaveData() {
        var form = qs('#frmGuardarDatosAocr');
        if (!form) {
            return;
        }

        var uppercaseInputs = form.querySelectorAll('input[type="text"]:not([readonly])');
        function normalizeUppercase(input) {
            if (input && typeof input.value === 'string') {
                input.value = input.value.toLocaleUpperCase('es-EC');
            }
        }
        Array.prototype.forEach.call(uppercaseInputs, function (input) {
            input.setAttribute('autocapitalize', 'characters');
            input.classList.add('firma-aocr__uppercase');
            input.addEventListener('input', function () { normalizeUppercase(input); });
            input.addEventListener('paste', function () {
                window.setTimeout(function () { normalizeUppercase(input); }, 0);
            });
            normalizeUppercase(input);
        });

        function validateLocal() {
            if (form.reportValidity && !form.reportValidity()) {
                showResult('Revise los campos obligatorios marcados. Los documentos siguen pendientes de envío.', false, null, '#firmaAocrResultadoDatos');
                return false;
            }
            var estado = qs('input[name="EstadoExplotador"]', form) || qs('input[name="estadoExplotador"]', form);
            var vencimiento = qs('input[name="FechaVencimiento"]', form) || qs('input[name="fechaVencimiento"]', form);
            var missing = [];
            if (!estado || !estado.value.trim()) {
                missing.push('Estado del explotador');
            }
            if (!vencimiento || !vencimiento.value) {
                missing.push('Fecha de vencimiento');
            }
            Array.prototype.forEach.call(form.querySelectorAll('[data-operacion-estacion]'), function (estacion) {
                var nombre = estacion.getAttribute('data-operacion-estacion');
                if (!estacion.querySelector('input[name$=".EquiposVuelo"]:checked')) { missing.push('Equipo de vuelo de estación ' + nombre); }
                if (!estacion.querySelector('input[name$=".Codigos"]:checked')) { missing.push('Tipo de operación de estación ' + nombre); }
            });
            if (missing.length) {
                showResult('Complete los campos obligatorios antes de enviar.', false, { camposFaltantes: missing }, '#firmaAocrResultadoDatos');
                return false;
            }
            return true;
        }

        var validateButton = qs('[data-validar-datos]', form);
        if (validateButton) {
            validateButton.addEventListener('click', function () {
                if (envioCoordinadorEnProceso || !validateLocal() || form.classList.contains('firma-aocr-is-loading')) {
                    return;
                }
                var page = qs('.firma-aocr') || form;
                if (page.querySelector('form.firma-aocr-is-loading')) { return; }
                if (!window.confirm('Se validará la información, se generarán los PDF actualizados y se enviarán al Coordinador para revisión. ¿Desea continuar?')) { return; }

                Array.prototype.forEach.call(uppercaseInputs, normalizeUppercase);
                var body = new FormData(form);
                var controles = Array.prototype.map.call(page.querySelectorAll('button, input, select, textarea'), function (el) {
                    var estado = { elemento: el, disabled: el.disabled };
                    if (el.type !== 'hidden') { el.disabled = true; }
                    return estado;
                });
                envioCoordinadorEnProceso = true;
                form.classList.add('firma-aocr-is-loading');
                function post(url, data) {
                    return fetch(url, {
                        method: 'POST', body: data, credentials: 'same-origin',
                        headers: { 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': tokenFrom(form) }
                    }).then(parseJson);
                }
                showResult('Validando y guardando datos AOCR...', true, null, '#firmaAocrResultadoDatos');
                post(form.getAttribute('action'), body)
                    .then(function (payload) {
                        if (payload.datosCompletos === false || (payload.data && payload.data.camposFaltantes && payload.data.camposFaltantes.length)) { throw payload; }
                        var tipos = (form.getAttribute('data-tipos-documento') || '').split(',').filter(function (tipo) { return !!tipo; });
                        if (!tipos.length) { throw { message: 'No hay documentos habilitados para enviar al Coordinador.' }; }
                        return tipos.reduce(function (secuencia, tipo) {
                            return secuencia.then(function () {
                                showResult('Generando PDF actualizado: ' + tipo + '...', true, null, '#firmaAocrResultadoDatos');
                                body.set('tipoDocumento', tipo);
                                return post(form.getAttribute('data-generar-url'), body);
                            });
                        }, Promise.resolve());
                    })
                    .then(function () {
                        showResult('Enviando documentos al Coordinador...', true, null, '#firmaAocrResultadoDatos');
                        return post(form.getAttribute('data-enviar-url'), body);
                    })
                    .then(function (payload) {
                        if (payload.ok !== true || !payload.data || payload.data.estadoExpediente !== 'DOCUMENTOS_FINALES_COORDINADOR') {
                            throw { message: 'El servidor no confirmó la remisión al Coordinador. No se puede dar el envío por completado.' };
                        }
                        showResult(payload.message || 'Información validada y documentos enviados al Coordinador.', true, payload.data, '#firmaAocrResultadoDatos');
                        window.setTimeout(function () {
                            if (payload.data && payload.data.redirectUrl) { window.location.assign(payload.data.redirectUrl); }
                            else { window.location.reload(); }
                        }, 900);
                    })
                    .catch(function (payload) {
                        showResult(payload && payload.message ? payload.message : 'No se pudo completar la validación y el envío al Coordinador.', false, payload ? payload.data : null, '#firmaAocrResultadoDatos');
                        controles.forEach(function (estado) { estado.elemento.disabled = estado.disabled; });
                        form.classList.remove('firma-aocr-is-loading');
                        envioCoordinadorEnProceso = false;
                    });
            });
        }

        form.addEventListener('submit', function (event) {
            event.preventDefault();
            Array.prototype.forEach.call(uppercaseInputs, normalizeUppercase);
            if (form.classList.contains('firma-aocr-is-loading') || !validateLocal()) {
                return;
            }

            var body = new FormData(form);

            setBusy(form, true);
            showResult('Guardando datos AOCR...', true);

            fetch(form.getAttribute('action'), {
                method: 'POST',
                body: body,
                credentials: 'same-origin',
                headers: {
                    'X-Requested-With': 'XMLHttpRequest',
                    'RequestVerificationToken': tokenFrom(form)
                }
            })
                .then(parseJson)
                .then(function (payload) {
                    showResult(payload.message || 'Datos AOCR guardados correctamente.', true, payload.data);
                    window.setTimeout(function () { window.location.reload(); }, 650);
                })
                .catch(function (payload) {
                    showResult(payload && payload.message ? payload.message : 'No se pudieron guardar los datos AOCR.', false, payload ? payload.data : null);
                })
                .then(function () {
                    setBusy(form, false);
                });
        });
    }

    function installSignature() {
        var forms = document.querySelectorAll('[data-firmar-documento], #frmFirmaAocr');
        if (!forms || !forms.length) {
            return;
        }

        Array.prototype.forEach.call(forms, function (form) {
            form.addEventListener('submit', function (event) {
            event.preventDefault();
            if (form.classList.contains('firma-aocr-is-loading')) {
                return;
            }

            var file = qs('input[name="certificadoDigital"]', form);
            var password = qs('input[name="passwordCertificado"]', form);
            if (!file || !file.files || !file.files.length) {
                showResult('Debe seleccionar el certificado digital .p12 o .pfx.', false);
                return;
            }

            var name = file.files[0].name || '';
            if (!/\.(p12|pfx)$/i.test(name)) {
                showResult('Solo se admiten certificados digitales .p12 o .pfx.', false);
                return;
            }

            if (!password || !password.value.trim()) {
                showResult('Debe ingresar la contrasena del certificado.', false);
                return;
            }

            var body = new FormData(form);

            setBusy(form, true);
            var resultadoFirma = qs('[data-resultado-firma]', form);
            showResult('Firmando el documento...', true, null, resultadoFirma);

            fetch(form.getAttribute('action'), {
                method: 'POST',
                body: body,
                credentials: 'same-origin',
                headers: {
                    'X-Requested-With': 'XMLHttpRequest',
                    'RequestVerificationToken': tokenFrom(form)
                }
            })
                .then(parseJson)
                .then(function (payload) {
                    showResult(payload.message || 'Documento firmado.', true, payload.data, resultadoFirma);
                    window.setTimeout(function () { window.location.reload(); }, 900);
                })
                .catch(function (payload) {
                    showResult(payload && payload.message ? payload.message : 'No se pudo firmar el documento.', false, null, resultadoFirma);
                })
                .then(function () {
                    setBusy(form, false);
                });
            });
        });
    }

    function installFinalSend() {
        var form = qs('[data-enviar-documentos]');
        if (!form) { return; }
        form.addEventListener('submit', function (event) {
            event.preventDefault();
            if (envioCoordinadorEnProceso || form.classList.contains('firma-aocr-is-loading')) { return; }
            if (!window.confirm('Se bloquearán los documentos y se enviarán al Coordinador para su revisión. ¿Desea continuar?')) { return; }
            setBusy(form, true);
            showResult('Enviando documentos al Coordinador...', true, null, '#firmaAocrResultadoEnvio');
            fetch(form.getAttribute('action'), {
                method: 'POST',
                body: new FormData(form),
                credentials: 'same-origin',
                headers: { 'X-Requested-With': 'XMLHttpRequest', 'RequestVerificationToken': tokenFrom(form) }
            }).then(parseJson).then(function (payload) {
                if (payload.ok !== true || !payload.data || payload.data.estadoExpediente !== 'DOCUMENTOS_FINALES_COORDINADOR') {
                    throw { message: 'El servidor no confirmó la remisión al Coordinador. No se puede dar el envío por completado.' };
                }
                var host = showResult(payload.message || 'Documentos enviados al Coordinador para revisión.', true, payload.data, '#firmaAocrResultadoEnvio');
                form.setAttribute('data-envio-confirmado', 'true');
                if (host && payload.data.redirectUrl) {
                    var volver = document.createElement('a');
                    volver.className = 'firma-aocr__btn firma-aocr__btn--outline';
                    volver.href = payload.data.redirectUrl;
                    volver.textContent = 'Volver a mi bandeja';
                    host.appendChild(volver);
                }
                if (host && host.scrollIntoView) { host.scrollIntoView({ behavior: 'smooth', block: 'center' }); }
            }).catch(function (payload) {
                var host = showResult(payload && payload.message ? payload.message : 'No se pudo completar el envío al Coordinador.', false, payload ? payload.data : null, '#firmaAocrResultadoEnvio');
                if (host && host.scrollIntoView) { host.scrollIntoView({ behavior: 'smooth', block: 'center' }); }
            }).then(function () {
                if (form.getAttribute('data-envio-confirmado') !== 'true') { setBusy(form, false); }
            });
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        installSaveData();
        installGenerate();
        installSignature();
        installFinalSend();
    });
}());
