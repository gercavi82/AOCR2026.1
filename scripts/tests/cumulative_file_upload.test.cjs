const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

const handlers = {};
let submittedFiles = [];
const input = {
    get files() { return submittedFiles; },
    set files(value) { submittedFiles = Array.from(value); },
    set value(value) { if (value === '') submittedFiles = []; },
    getAttribute() { return null; },
    addEventListener(event, handler) { handlers[event] = handler; }
};
class DataTransfer {
    constructor() {
        this.files = [];
        this.items = { add: file => this.files.push(file) };
    }
}
const window = { DataTransfer };
const document = { readyState: 'complete', querySelectorAll: () => [input] };
vm.runInNewContext(fs.readFileSync(path.join(__dirname,
    '../../CapaPresentacion/Scripts/aocr-cumulative-file-upload.js'), 'utf8'),
    { window, document, console });

const first = { name: 'OpSpecs-corregido.pdf', size: 1024, lastModified: 1 };
input.files = [first];
handlers.change();
assert.equal(input.getFileCount(), 1);
assert.equal(input.files.length, 1, 'El formulario debe conservar el archivo que muestra seleccionado');
assert.equal(input.files[0], first);

const second = { name: 'Anexo.pdf', size: 2048, lastModified: 2 };
input.files = [second];
handlers.change();
assert.equal(input.files.length, 2, 'Una segunda selección debe conservar ambos adjuntos');
assert.equal(input.files[0], first);
assert.equal(input.files[1], second);
// Recuperar los adjuntos antes del envío, incluso si un script antiguo vació el input.
input.value = '';
assert.equal(input.files.length, 0);
assert.equal(input.getFileCount(), 2);
window.AOCRCumulativeUpload.rebuildFiles(input);
assert.equal(input.files.length, 2);
assert.equal(input.files[0], first);
assert.equal(input.files[1], second);
input.clearCumulativeFiles();
assert.equal(input.files.length, 0);
assert.equal(input.getFileCount(), 0);
console.log('Correcto: archivo enviado, acumulación y limpieza explícita.');
