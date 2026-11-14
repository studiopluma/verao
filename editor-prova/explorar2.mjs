import { readFileSync, writeFileSync } from 'node:fs';
import { createDocxEditor } from '@docx-editor.dev/core';

const bytes = new Uint8Array(readFileSync('../modelos-docx-reais/01_Contrato_Projeto_Arquitetura_Modelo.docx'));
const editor = createDocxEditor({});
try {
  editor.load(bytes);
  console.log('load ok; handle:', editor.getDocumentHandle());
  const r = await editor.save();
  console.log('save() devolveu:', r?.constructor?.name, r?.byteLength);
  writeFileSync('saida-sem-edicao-01.docx', Buffer.from(r));
} catch (e) {
  console.log('ERRO:', e?.name, String(e?.message).slice(0, 300));
  console.log(String(e?.stack).split('\n').slice(0, 5).map(l => l.slice(0, 160)).join('\n'));
}
