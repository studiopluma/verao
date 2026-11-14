import { readFileSync } from 'node:fs';
import { createDocxEditor } from '@docx-editor.dev/core';

const bytes = new Uint8Array(readFileSync('../modelos-docx-reais/01_Contrato_Projeto_Arquitetura_Modelo.docx'));
const editor = createDocxEditor({ document: bytes });
console.log('chaves do editor:', Object.keys(editor).slice(0, 60));
const proto = Object.getPrototypeOf(editor);
console.log('métodos do protótipo:', Object.getOwnPropertyNames(proto).slice(0, 60));
for (const k of Object.keys(editor)) {
  const v = editor[k];
  if (v && typeof v === 'object') console.log('  ', k, '->', Object.keys(v).slice(0, 25).join(', '));
}
