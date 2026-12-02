(function () {
    if (window.__aocrLvEaeAutoFlowLoaded) {
        return;
    }

    window.__aocrLvEaeAutoFlowLoaded = true;

    function notify(type, message) {
        if (!message) {
            return;
        }

        if (window.Site && typeof window.Site.notify === 'function') {
            try {
                window.Site.notify(message, type);
                return;
            } catch (error) {
            }
        }

        if (window.toastr && typeof window.toastr[type] === 'function') {
            window.toastr[type](message);
            return;
        }

        if (window.Swal && typeof window.Swal.fire === 'function') {
            window.Swal.fire({
                icon: type === 'success' ? 'success' : (type === 'warning' ? 'warning' : 'error'),
                text: message,
                confirmButtonText: 'Aceptar'
            });
            return;
        }

        window.alert(message);
    }

    function readResponsePayload(response) {
        if (window.AOCR && typeof window.AOCR.readFetchPayload === 'function') {
            return window.AOCR.readFetchPayload(response);
        }

        var contentType = response.headers.get('content-type') || '';
        if (contentType.indexOf('application/json') >= 0) {
            return response.json();
        }

        return response.text().then(function (text) {
            return {
                rawText: text,
                message: text
            };
        });
    }

    function handleUnauthorizedPayload(payload) {
        return !!(window.AOCR
            && typeof window.AOCR.handleUnauthorizedFetch === 'function'
            && window.AOCR.handleUnauthorizedFetch(payload));
    }

    function setButtonsBusy(form, busy, activeButton) {
        if (!form) {
            return;
        }

        Array.prototype.forEach.call(form.querySelectorAll('button[type="submit"], input[type="submit"]'), function (button) {
            if (!button.getAttribute('data-original-label')) {
                button.setAttribute('data-original-label', button.tagName === 'INPUT' ? (button.value || '') : button.innerHTML);
            }

            button.disabled = !!busy;
            if (!busy) {
                if (button.tagName === 'INPUT') {
                    button.value = button.getAttribute('data-original-label') || button.value;
                } else {
                    button.innerHTML = button.getAttribute('data-original-label') || button.innerHTML;
                }
                return;
            }

            if (activeButton && button !== activeButton) {
                return;
            }

            if (button.tagName === 'INPUT') {
                button.value = 'Procesando...';
                return;
            }

            button.innerHTML = '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span> Procesando...';
        });
    }

    function submitFormAsAjax(form, submitter, guardarBorrador) {
        var formData = new FormData(form);
        if (guardarBorrador) {
            formData.set('lvSubmitAction', 'guardar');
            formData.set('finalizar', 'false');
        }
        var headers = { 'X-Requested-With': 'XMLHttpRequest' };
        var antiForgeryInput = form.querySelector('input[name="__RequestVerificationToken"]')
            || document.querySelector('#__AjaxAntiForgeryForm input[name="__RequestVerificationToken"]')
            || document.querySelector('input[name="__RequestVerificationToken"]');

        if (submitter && submitter.name && !formData.has(submitter.name)) {
            formData.append(submitter.name, submitter.value || '');
        }

        if (antiForgeryInput && antiForgeryInput.value) {
            if (!formData.has('__RequestVerificationToken')) {
                formData.append('__RequestVerificationToken', antiForgeryInput.value);
            }

            headers.RequestVerificationToken = antiForgeryInput.value;
            headers.__RequestVerificationToken = antiForgeryInput.value;
        }

        return fetch(form.action, {
            method: (form.method || 'POST').toUpperCase(),
            credentials: 'same-origin',
            headers: headers,
            body: formData
        })
        .then(function (response) {
            if (response && response.redirected && /\/Account\/Login/i.test(response.url || '')) {
                var loginPayload = {
                    success: false,
                    code: 401,
                    requiresLogin: true,
                    redirectUrl: window.AOCR && typeof window.AOCR.buildLoginUrl === 'function'
                        ? window.AOCR.buildLoginUrl()
                        : response.url,
                    message: 'La sesi\u00f3n expir\u00f3 o la aplicaci\u00f3n se reinici\u00f3. Inicie sesi\u00f3n nuevamente y vuelva a finalizar la LV/EAE.'
                };

                if (!guardarBorrador && handleUnauthorizedPayload(loginPayload)) {
                    return null;
                }

                throw new Error(loginPayload.message);
            }

            return readResponsePayload(response).then(function (payload) {
                if (!guardarBorrador && handleUnauthorizedPayload(payload)) {
                    return null;
                }

                if (!response.ok || !payload || payload.success === false) {
                    if (payload && payload.pendientes && window.AOCRValidacionLv && form.getAttribute('data-lv-resultados')) {
                        window.AOCRValidacionLv.mostrar(form, payload, true);
                    }
                    throw new Error(payload && payload.message ? payload.message : 'No se pudo completar la operacion.');
                }

                // El primer guardado asigna el ID de la LV de esta estación.
                // Las siguientes acciones deben enviar esa identidad, no el cero inicial.
                if (payload.codigoLista) {
                    Array.prototype.forEach.call(form.querySelectorAll('input[name="lvCodigoLista"]'), function (input) {
                        input.value = payload.codigoLista;
                    });
                }
                return payload;
            });
        });
    }

    function bindStationNavigation(form) {
        var dirty = false;
        var saving = false;
        form.addEventListener('input', function () { dirty = true; });
        form.addEventListener('change', function () { dirty = true; });
        Array.prototype.forEach.call(document.querySelectorAll('.aocr-estaciones-nav a'), function (link) {
            link.addEventListener('click', function (event) {
                if (!dirty && !saving) return;
                event.preventDefault();
                if (saving) return;
                if (window.validarComentariosLvEae && !window.validarComentariosLvEae(form, false, 'guardar')) return;
                saving = true;
                form.setAttribute('data-lv-station-saving', 'true');
                setButtonsBusy(form, true);
                var request = submitFormAsAjax(form, null, true);
                // FormData already captured the current station and its answers.
                var inputs = Array.prototype.filter.call(form.querySelectorAll('input, textarea, select'), function (input) {
                    return !input.disabled;
                });
                inputs.forEach(function (input) { input.disabled = true; });
                request.then(function (payload) {
                    if (!payload || payload.success !== true || payload.finalized || payload.signed)
                        throw new Error('No se pudo guardar el avance. La LV pudo cambiar de estado; conserve sus cambios y revise la estación.');
                    var identity = form.querySelector('input[name="lvCodigoLista"]');
                    if (identity && payload.codigoLista) identity.value = payload.codigoLista;
                    dirty = false;
                    window.location.assign(link.href);
                }).catch(function (error) {
                    notify('error', error.message || 'No se pudo guardar el avance. Permanece en la estación actual.');
                }).then(function () {
                    saving = false;
                    form.removeAttribute('data-lv-station-saving');
                    inputs.forEach(function (input) { input.disabled = false; });
                    setButtonsBusy(form, false);
                });
            });
        });
    }

    function consumeAutoFlowFlags() {
        if (!window.history || typeof window.history.replaceState !== 'function' || !window.URL) {
            return;
        }

        var url = new window.URL(window.location.href);
        var changed = false;

        ['lvAutoFlow', 'lvAutoOpen', 'autoOpenInformeTecnico', 'autoFocusInformeFirma'].forEach(function (key) {
            if (url.searchParams.has(key)) {
                url.searchParams.delete(key);
                changed = true;
            }
        });

        if (changed) {
            window.history.replaceState({}, document.title, url.pathname + (url.search || '') + (url.hash || ''));
        }
    }

    function focusSignatureSection(modalElement) {
        if (!modalElement) {
            return;
        }

        var section = modalElement.querySelector('[data-lv-signature-section="true"]');
        if (!section) {
            return;
        }

        if (typeof section.scrollIntoView === 'function') {
            section.scrollIntoView({ behavior: 'smooth', block: 'start' });
        }

        var target = section.querySelector('input[name="CertificadoInspector"]')
            || section.querySelector('input[name="passwordCertificado"]')
            || section;

        if (!target || typeof target.focus !== 'function') {
            return;
        }

        window.setTimeout(function () {
            try {
                target.focus({ preventScroll: true });
            } catch (error) {
                target.focus();
            }
        }, 220);
    }

    function validarCompletitudCliente(form) {
        if (!window.AOCRValidacionLv) return 'No se pudo cargar la validacion. Recargue la pagina.';
        var resultado = window.AOCRValidacionLv.validar(form, true);
        return resultado.esValida ? null : resultado.message;
    }

    function bindLvEditorForm(form) {
        if (!form || form.getAttribute('data-lv-auto-flow-bound') === 'true') {
            return;
        }

        form.setAttribute('data-lv-auto-flow-bound', 'true');
        bindStationNavigation(form);

        form.addEventListener('submit', function (event) {
            if (form.getAttribute('data-lv-station-saving') === 'true') {
                event.preventDefault();
                return;
            }
            if (event.defaultPrevented) {
                return;
            }

            var submitter = event && event.submitter ? event.submitter : null;
            var action = submitter && submitter.getAttribute('data-lv-submit-action')
                ? submitter.getAttribute('data-lv-submit-action')
                : (form.getAttribute('data-lv-last-action') || 'guardar');

            var errorValidacion = action === 'finalizar' ? validarCompletitudCliente(form) : null;
            if (errorValidacion) {
                event.preventDefault();
                notify('warning', errorValidacion);
                return;
            }

            event.preventDefault();
            setButtonsBusy(form, true, submitter);

            submitFormAsAjax(form, submitter)
                .then(function (payload) {
                    if (!payload) {
                        return;
                    }

                    notify('success', payload.message || (action === 'finalizar' ? 'Lista de verificación operacional EAE finalizada correctamente.' : 'Lista de verificación guardada correctamente.'));
                    if (payload.redirectUrl) {
                        window.location.assign(payload.redirectUrl);
                    }
                })
                .catch(function (error) {
                    notify('error', error && error.message ? error.message : 'No se pudo procesar la lista de verificación operacional EAE.');
                })
                .finally(function () {
                    setButtonsBusy(form, false, submitter);
                });
        });
    }

    function bindLvSignatureForm(form) {
        if (!form || form.getAttribute('data-lv-signature-bound') === 'true') {
            return;
        }

        form.setAttribute('data-lv-signature-bound', 'true');

        form.addEventListener('submit', function (event) {
            event.preventDefault();

            var submitter = event && event.submitter ? event.submitter : form.querySelector('button[type="submit"], input[type="submit"]');
            var certInput = form.querySelector('input[name="CertificadoInspector"]');
            var passwordInput = form.querySelector('input[name="passwordCertificado"]');

            if (certInput && (!certInput.files || certInput.files.length === 0)) {
                notify('warning', 'Seleccione un certificado digital .p12 o .pfx para firmar la LV/EAE.');
                certInput.focus();
                return;
            }

            if (passwordInput && !passwordInput.value.trim()) {
                notify('warning', 'Ingrese la contraseña del certificado digital para firmar la LV/EAE.');
                passwordInput.focus();
                return;
            }

            setButtonsBusy(form, true, submitter);

            submitFormAsAjax(form, submitter)
                .then(function (payload) {
                    if (!payload) {
                        return;
                    }

                    notify('success', payload.message || 'Lista de verificación operacional EAE firmada correctamente.');
                    window.location.assign(payload.redirectUrl || window.location.href);
                })
                .catch(function (error) {
                    notify('error', error && error.message ? error.message : 'No se pudo firmar la lista de verificación operacional EAE.');
                })
                .finally(function () {
                    setButtonsBusy(form, false, submitter);
                });
        });
    }

    function bindSignatureAutoFocus() {
        var modalElement = document.getElementById('modalListaVerificacionOperacionalEae');
        if (!modalElement) {
            return;
        }

        if ((modalElement.getAttribute('data-auto-open-signature') || 'false') !== 'true') {
            return;
        }

        var onShown = function () {
            focusSignatureSection(modalElement);
            modalElement.removeEventListener('shown.bs.modal', onShown);
        };

        modalElement.addEventListener('shown.bs.modal', onShown);
    }

    function openInformeTecnicoIfRequested() {
        var state = document.getElementById('aocrLvEaeAutoFlowState');
        if (!state || (state.getAttribute('data-auto-open-informe') || 'false') !== 'true') {
            return;
        }

        var url = state.getAttribute('data-informe-url') || '';
        var autoFocusSignature = (state.getAttribute('data-auto-focus-informe-firma') || 'false') === 'true';
        if (!url) {
            return;
        }

        window.setTimeout(function () {
            if (window.AOCRInformeTecnicoModal && typeof window.AOCRInformeTecnicoModal.open === 'function') {
                window.AOCRInformeTecnicoModal.open(url, { focusSignaturePanel: autoFocusSignature });
                return;
            }

            var trigger = document.querySelector('.aocr-btn-informe-tecnico[data-url]');
            if (trigger && typeof trigger.click === 'function') {
                trigger.click();
            }
        }, 360);
    }

    function init() {
        Array.prototype.forEach.call(
            document.querySelectorAll('#bloqueListaVerificacionOperacionalEae form[action*="GuardarListaVerificacionOperacionalEae"]'),
            bindLvEditorForm);

        Array.prototype.forEach.call(
            document.querySelectorAll('#bloqueListaVerificacionOperacionalEae form[data-lv-signature-form="true"], #bloqueListaVerificacionOperacionalEae form[action*="FirmarListaVerificacionOperacionalEae"]'),
            bindLvSignatureForm);

        bindSignatureAutoFocus();
        openInformeTecnicoIfRequested();
        consumeAutoFlowFlags();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
        return;
    }

    init();
})();
