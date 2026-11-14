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
    /** Troca as cores do editor pelas do Verão (paleta da hora, vinda do C#). O papel do documento não muda. */
    tema(c) {
      const hsl = (hex) => {
        const n = parseInt(hex.slice(1), 16), r = (n >> 16) / 255, g = ((n >> 8) & 255) / 255, b = (n & 255) / 255;
        const mx = Math.max(r, g, b), mn = Math.min(r, g, b), l = (mx + mn) / 2, d = mx - mn;
        let h = 0, s = 0;
        if (d) {
          s = d / (1 - Math.abs(2 * l - 1));
          h = mx === r ? ((g - b) / d) % 6 : mx === g ? (b - r) / d + 2 : (r - g) / d + 4;
          h = (h * 60 + 360) % 360;
        }
        return `${h.toFixed(1)} ${(s * 100).toFixed(1)}% ${(l * 100).toFixed(1)}%`;
      };
      const v = {
        '--doc-bg': c.Fundo, '--doc-bg-subtle': c.Realce, '--doc-bg-hover': c.Realce, '--doc-bg-input': c.SuperficieAlta,
        '--doc-surface': c.Superficie, '--doc-card': c.Superficie,
        '--doc-border': c.Linha, '--doc-border-light': c.Linha, '--doc-border-dark': c.LinhaForte, '--doc-border-input': c.LinhaForte,
        '--doc-text': c.Texto, '--doc-text-muted': c.Texto3,
        '--doc-primary': c.Marca, '--doc-primary-hover': c.MarcaForte, '--doc-primary-light': c.MarcaSuave,
        '--doc-on-primary': c.SobreMarca, '--doc-accent': c.Marca, '--doc-accent-bg': c.MarcaSuave,
        '--doc-link': c.MarcaForte, '--doc-error': c.Alerta, '--doc-error-bg': c.AlertaSuave,
        '--doc-focus-ring': c.Marca + '66',
        // as variáveis em HSL do tema do editor (menus, botões, caixas)
        '--background': hsl(c.Superficie), '--foreground': hsl(c.Texto), '--card': hsl(c.Superficie), '--card-foreground': hsl(c.Texto),
        '--popover': hsl(c.Superficie), '--popover-foreground': hsl(c.Texto),
        '--primary': hsl(c.Marca), '--primary-foreground': hsl(c.SobreMarca),
        '--secondary': hsl(c.Realce), '--secondary-foreground': hsl(c.Texto),
        '--muted': hsl(c.Realce), '--muted-foreground': hsl(c.Texto3),
        '--accent': hsl(c.MarcaSuave), '--accent-foreground': hsl(c.MarcaForte),
        '--border': hsl(c.Linha), '--input': hsl(c.LinhaForte), '--ring': hsl(c.Marca),
        '--destructive': hsl(c.Alerta),
      };
      let estilo = document.getElementById('tema-verao');
      if (!estilo) { estilo = document.createElement('style'); estilo.id = 'tema-verao'; document.head.appendChild(estilo); }
      // Seletor reforçado: o editor declara as variáveis na própria classe dele (e numa variante .dark).
      const corpo = Object.entries(v).map(([k, x]) => `${k}:${x}`).join(';');
      estilo.textContent =
        `html,body{background:${c.Fundo}}` +
        `.docx-editor.docx-editor.docx-editor,.docx-editor.dark.docx-editor.docx-editor,.docx-editor.docx-editor .docx-editor{${corpo}}`;
      document.documentElement.style.colorScheme = c.Noite === '1' ? 'dark' : 'light';
      return 'ok';
    },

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
            menu={{
              // Imagem, tabela, caixa de texto e gráfico vêm do menu Inserir do próprio editor.
              reportIssue: false,   // o padrão abriria o suporte DO EDITOR, não o do Verão
              onSave: () => enviar({ t: 'pedidoSalvar' }),
              // Abrir outro arquivo por aqui trocaria o documento por baixo do aplicativo: avisamos o C#,
              // para "Salvar no modelo" não gravar um arquivo estranho em cima do modelo.
              onOpenFile: (arquivo) => enviar({ t: 'abriuOutro', nome: arquivo && arquivo.name ? arquivo.name : '' }),
            }}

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
