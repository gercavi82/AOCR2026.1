const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const source = fs.readFileSync('CapaPresentacion/Scripts/firma-aocr.js', 'utf8');

function setup({ fail, tipos = 'RECONOCIMIENTO,CONDICIONES_LIMITACIONES', missingEquipment = false, wrongState = false } = {}) {
    const classes = () => {
        const values = new Set();
        return { add: x => values.add(x), remove: x => values.delete(x), contains: x => values.has(x), toggle: (x, yes) => yes ? values.add(x) : values.delete(x) };
    };
    const input = (type, value, disabled = false) => ({ type, value, disabled, classList: classes(), setAttribute() {}, addEventListener() {} });
    const button = input('button', '');
    button.addEventListener = (event, handler) => { button[event] = handler; };
    const estado = input('text', 'QATAR');
    const fecha = input('date', '2030-12-31');
    const bloqueado = input('button', '', true);
    const token = input('hidden', 'token-prueba');
    const result = { innerHTML: '' };
    const station = {
        getAttribute: () => 'UIO',
        querySelector: selector => selector.includes('EquiposVuelo') && missingEquipment ? null : {}
    };
    const attributes = { action: '/guardar', 'data-generar-url': '/generar', 'data-enviar-url': '/enviar', 'data-tipos-documento': tipos };
    const form = {
        classList: classes(), reportValidity: () => true, getAttribute: x => attributes[x],
        querySelector(selector) {
            if (selector.includes('EstadoExplotador')) return estado;
            if (selector.includes('FechaVencimiento')) return fecha;
            if (selector.includes('__RequestVerificationToken')) return token;
            if (selector === '[data-validar-datos]') return button;
            return null;
        },
        querySelectorAll: selector => selector === '[data-operacion-estacion]' ? [station] : [],
        addEventListener() {}
    };
    const page = { querySelector: () => null, querySelectorAll: () => [button, estado, fecha, bloqueado, token] };
    const document = {
        querySelector: x => ({ '#frmGuardarDatosAocr': form, '.firma-aocr': page, '#firmaAocrResultadoDatos': result })[x] || null,
        querySelectorAll: () => [],
        addEventListener: (_, handler) => handler()
    };
    const calls = [], timers = [], redirects = [];
    class FormDataMock {
        constructor() { this.values = new Map([['solicitudId', '3'], ['DatosDocumentales.Estaciones[0].EquiposVuelo', 'B737-800']]); }
        set(k, v) { this.values.set(k, v); }
        get(k) { return this.values.get(k); }
    }
    const fetch = async (url, options) => {
        const tipo = options.body.get('tipoDocumento');
        const key = url === '/generar' ? tipo : url;
        calls.push({ url, tipo, equipo: options.body.get('DatosDocumentales.Estaciones[0].EquiposVuelo') });
        const ok = fail !== key;
        const payload = !ok ? { ok: false, message: 'FALLO ' + key } : url === '/enviar'
            ? { ok: true, message: 'ENVIADO', data: { estadoExpediente: wrongState ? 'BORRADOR' : 'DOCUMENTOS_FINALES_COORDINADOR', redirectUrl: '/bandeja' } }
            : { ok: true, datosCompletos: true, data: { camposFaltantes: [] } };
        return { ok, text: async () => JSON.stringify(payload) };
    };
    vm.runInNewContext(source, { document, fetch, FormData: FormDataMock, window: { confirm: () => true, setTimeout: f => timers.push(f), location: { assign: x => redirects.push(x), reload: () => redirects.push('reload') } } });
    return { button, estado, bloqueado, result, calls, timers, redirects };
}

(async () => {
    let t = setup();
    t.button.click(); t.button.click();
    await new Promise(setImmediate);
    assert.deepEqual(t.calls.map(c => c.url === '/generar' ? c.tipo : c.url), ['/guardar', 'RECONOCIMIENTO', 'CONDICIONES_LIMITACIONES', '/enviar']);
    assert.ok(t.calls.every(c => c.equipo === 'B737-800'));
    assert.ok(t.result.innerHTML.includes('ENVIADO'));
    t.timers.forEach(f => f()); assert.deepEqual(t.redirects, ['/bandeja']);

    for (const fail of ['/guardar', 'RECONOCIMIENTO', 'CONDICIONES_LIMITACIONES', '/enviar']) {
        t = setup({ fail }); t.button.click(); await new Promise(setImmediate);
        assert.ok(t.result.innerHTML.includes('FALLO'));
        assert.equal(t.timers.length, 0);
        assert.equal(t.button.disabled, false);
        assert.equal(t.estado.disabled, false);
        assert.equal(t.bloqueado.disabled, true);
        if (fail !== '/enviar') assert.ok(!t.calls.some(c => c.url === '/enviar'));
    }
    t = setup({ wrongState: true }); t.button.click(); await new Promise(setImmediate);
    assert.equal(t.timers.length, 0); assert.ok(!t.result.innerHTML.includes('ENVIADO'));

    t = setup({ tipos: 'CONDICIONES_LIMITACIONES' }); t.button.click(); await new Promise(setImmediate);
    assert.deepEqual(t.calls.map(c => c.url === '/generar' ? c.tipo : c.url), ['/guardar', 'CONDICIONES_LIMITACIONES', '/enviar']);

    t = setup({ missingEquipment: true }); t.button.click(); await new Promise(setImmediate);
    assert.equal(t.calls.length, 0); assert.ok(t.result.innerHTML.includes('Equipo de vuelo'));
    console.log('OK: equipos por estación, envío secuencial, doble clic, fallos y confirmación del Coordinador.');
})().catch(error => { console.error(error); process.exitCode = 1; });
