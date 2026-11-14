import React, { useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { DocxEditor } from '@docx-editor.dev/react';
import { ptBR } from '@docx-editor.dev/i18n/pt-BR';
import '@docx-editor.dev/core/styles/editor.css';

// A página do editor de Documentos DENTRO do Verão. O C# conversa com ela por duas portas:
//   C# -> página: window.verao.abrir / salvar / inserir  (via NativeWebView.InvokeScript)
//   página -> C#: mensagens JSON (via window.chrome.webview.postMessage -> WebMessageReceived)
// Arquivos viajam como base64 (um .docx pesa algumas dezenas de KB a poucos MB).

function enviar(objeto) {
  const texto = JSON.stringify(objeto);
  if (window.chrome && window.chrome.webview) window.chrome.webview.postMessage(texto);
  else if (typeof window.invokeCSharpAction === 'function') window.invokeCSharpAction(texto);
  else console.log('[sem ponte com o Verão]', texto);
}

function bytesParaBase64(buffer) {
  const bytes = new Uint8Array(buffer);
  let binario = '';
  const passo = 0x8000;
  for (let i = 0; i < bytes.length; i += passo) binario += String.fromCharCode.apply(null, bytes.subarray(i, i + passo));
  return btoa(binario);
}

function base64ParaBytes(b64) {
  const binario = atob(b64);
  const bytes = new Uint8Array(binario.length);
  for (let i = 0; i < binario.length; i++) bytes[i] = binario.charCodeAt(i);
  return bytes;
}

// Os campos {{...}} ficam com realce amarelo (w:highlight) no editor, para a pessoa ver o que é campo.
// O motor de Documentos (Docx.Preencher) tira esse realce dos trechos que ele preenche.

function App() {
  const ref = useRef(null);
  const [documento, setDocumento] = useState(null);
  const [chave, setChave] = useState(0);
  const carregando = useRef(false);
  const alterado = useRef(false);
  const relogioDoRascunho = useRef(null);

  // Uma cópia automática alguns segundos depois da ÚLTIMA alteração: se a janela do editor for refeita
  // (a pessoa trocou de tela no menu e voltou), o aplicativo devolve esta cópia e nada se perde.
  function agendarRascunho() {
    if (relogioDoRascunho.current) clearTimeout(relogioDoRascunho.current);
    relogioDoRascunho.current = setTimeout(async () => {
      try {
        const buffer = await ref.current.save();
        if (buffer) enviar({ t: 'rascunho', dados: bytesParaBase64(buffer) });
      } catch { /* o rascunho é só uma rede de segurança */ }
    }, 3000);
  }

  window.verao = {
    /** Abre um .docx (base64) no editor. Quem chamou espera a mensagem {t:'pronto'}. */
    abrir(b64) {
      alterado.current = false;
      carregando.current = true;
      setDocumento(base64ParaBytes(b64));
      setChave((k) => k + 1);   // remonta o editor: documento novo, estado novo
      return 'ok';
    },

    /** Pede o arquivo atual; a resposta chega como {t:'salvo', id, dados}. */
    async salvar(id) {
      try {
        const buffer = await ref.current.save();
        if (!buffer) { enviar({ t: 'erro', id, mensagem: 'O editor não devolveu o arquivo.' }); return 'sem-arquivo'; }
        enviar({ t: 'salvo', id, dados: bytesParaBase64(buffer) });
        alterado.current = false;
        return 'ok';
      } catch (e) {
        enviar({ t: 'erro', id, mensagem: String(e && e.message ? e.message : e) });
        return 'erro';
      }
    },

    /** Insere texto no ponto do cursor (ou no lugar da seleção). Com destaque = é um campo. */
    inserir(texto, destacar) {
      const r = ref.current;
      const e = r && r.getEditor && r.getEditor();
      if (!r || !e) return 'sem-editor';
      r.focus();

      // Quais ocorrências do texto já existiam, para reconhecer a que vai nascer agora.
      const chaveDe = (m) => `${m.blockId}|${m.start}`;
      const antes = new Set((destacar ? e.findMatches(texto) : []).map(chaveDe));

      // Texto COMUM: herda a fonte, o tamanho e a cor de onde o cursor está. (Colar HTML com fundo
      // criava um trecho sem fonte nenhuma, e o valor preenchido depois sairia com outra letra.)
      const resultado = r.exec({ type: 'pasteWithoutFormatting', text: texto });
      if (!destacar) return JSON.stringify(resultado ?? 'ok');

      // O destaque vem DEPOIS, sobre o trecho recém-inserido: só acrescenta o realce, mantém o resto.
      const novo = e.findMatches(texto).find((m) => !antes.has(chaveDe(m)));
      if (!novo) return 'inserido-sem-destaque';
      e.selectMatch(novo);
      r.exec({ type: 'setMarkAttr', mark: 'highlight', attr: 'val', value: 'yellow' });

      // O campo recém-destacado está SELECIONADO: sem soltar a seleção, o próximo campo inserido o substituiria
      // (foi o defeito que a prova na janela de verdade mostrou: três campos inseridos, um só no texto).
      // Uma seta para a direita leva o cursor para o fim do campo e deixa a seleção vazia.
      const alvo = document.activeElement;
      if (alvo) {
        for (const tipo of ['keydown', 'keyup'])
          alvo.dispatchEvent(new KeyboardEvent(tipo, { key: 'ArrowRight', code: 'ArrowRight', keyCode: 39, bubbles: true, cancelable: true }));
      }
      return 'ok';
    },

    /** Seleciona a primeira ocorrência de um texto (os testes usam; serve também para "achar e trocar"). */
    selecionarPrimeiro(texto) {
      const r = ref.current;
      const e = r && r.getEditor && r.getEditor();
      if (!e) return 'sem-editor';
      const achados = e.findMatches(texto);
      if (!achados || achados.length === 0) return 'nao-achei';
      e.selectMatch(achados[0]);
      r.focus();
      return 'ok';
    },

    /** O texto selecionado agora (para transformar uma seleção em campo). */
    selecionado() {
      const e = ref.current && ref.current.getEditor && ref.current.getEditor();
      try { return e ? String(e.query({ type: 'selectedText' }) ?? '') : ''; } catch { return ''; }
    },
  };

  return (
    <div style={{ height: '100vh', display: 'flex', flexDirection: 'column' }}>
      <div style={{ flex: 1, minHeight: 0 }}>
        {documento && (
          <DocxEditor
            key={chave}
            ref={ref}
            document={documento}
            mode="edit"
            menu={false}
            i18n={ptBR}
            locale="pt-BR"
            onReady={() => { carregando.current = false; enviar({ t: 'pronto' }); }}
            onChange={() => {
              if (carregando.current) return;
              agendarRascunho();
              if (alterado.current) return;
              alterado.current = true;
              enviar({ t: 'alterado' });
            }}
            onSave={() => enviar({ t: 'pedidoSalvar' })}
          />
        )}
      </div>
    </div>
  );
}

createRoot(document.getElementById('raiz')).render(<App />);
enviar({ t: 'carregada' });
