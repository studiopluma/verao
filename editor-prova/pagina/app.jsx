import React, { useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { DocxEditor } from '@docx-editor.dev/react';
import '@docx-editor.dev/core/styles/editor.css';

// Página de PROVA (não faz parte do Verão): abre um .docx servido pelo servidorzinho local, deixa o
// roteiro de teste editar e salvar, e devolve o arquivo salvo ao servidor para comparar com o original.
function App() {
  const ref = useRef(null);
  const [doc, setDoc] = useState(null);
  const [chave, setChave] = useState(0);

  window.prova = {
    ref,
    async abrir(nome) {
      const resp = await fetch('/docs/' + encodeURIComponent(nome));
      const bytes = new Uint8Array(await resp.arrayBuffer());
      setDoc(bytes);
      setChave((k) => k + 1);   // remonta o editor com o arquivo novo
      return bytes.byteLength;
    },
    async salvar(nome) {
      const buf = await ref.current.save();
      if (!buf) return -1;
      await fetch('/salvar/' + encodeURIComponent(nome), { method: 'POST', body: buf });
      return buf.byteLength;
    },
    ed() { return ref.current?.getEditor?.(); },
  };

  return (
    <div style={{ height: '100vh', display: 'flex', flexDirection: 'column' }}>
      <div style={{ flex: 1, minHeight: 0 }}>
        {doc && <DocxEditor key={chave} ref={ref} document={doc} mode="edit" />}
      </div>
    </div>
  );
}

createRoot(document.getElementById('raiz')).render(<App />);
