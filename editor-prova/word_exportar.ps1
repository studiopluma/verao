# Abre cada .docx no Word de verdade (somente leitura, SEM reparo automático) e exporta para PDF.
# Os originais nunca são alterados: o Word abre em modo somente leitura.
$ErrorActionPreference = 'Stop'
$base = 'C:\Dev\GEA\editor-prova'
$saida = Join-Path $base 'word-pdf'
New-Item -ItemType Directory -Force $saida | Out-Null

$arquivos = [ordered]@{
  'original-00'  = 'C:\Dev\GEA\modelos-docx-reais\00_Orientacoes_de_Uso.docx'
  'original-01'  = 'C:\Dev\GEA\modelos-docx-reais\01_Contrato_Projeto_Arquitetura_Modelo.docx'
  'original-02'  = 'C:\Dev\GEA\modelos-docx-reais\02_Anexo_I_Escopo_e_Entregaveis.docx'
  'salvo-00'     = Join-Path $base 'saidas\sem-edicao-00.docx'
  'salvo-01'     = Join-Path $base 'saidas\sem-edicao-01.docx'
  'salvo-02'     = Join-Path $base 'saidas\sem-edicao-02.docx'
  'editado-01'   = Join-Path $base 'saidas\editado-01.docx'
}

$word = New-Object -ComObject Word.Application
$word.Visible = $false
$word.DisplayAlerts = 0
try {
  "Word $($word.Version) (build $($word.Build))"
  foreach ($nome in $arquivos.Keys) {
    $caminho = [string]$arquivos[$nome]
    try {
      # Open(FileName, ConfirmConversions, ReadOnly, AddToRecentFiles, ..., OpenAndRepair=false)
      $doc = $word.Documents.Open([ref]$caminho, [ref]$false, [ref]$true, [ref]$false)
      $paginas = $doc.ComputeStatistics(2)       # wdStatisticPages
      $palavras = $doc.ComputeStatistics(0)      # wdStatisticWords
      $pdf = [string](Join-Path $saida ($nome + '.pdf'))
      $doc.SaveAs2([ref]$pdf, [ref]17)   # wdFormatPDF
      "{0,-12} abriu SEM erro | páginas={1,3} palavras={2,5} tabelas={3} seções={4} compat={5}" -f $nome, $paginas, $palavras, $doc.Tables.Count, $doc.Sections.Count, $doc.CompatibilityMode
      $doc.Close([ref]$false)
    } catch {
      "{0,-12} FALHOU: {1}" -f $nome, $_.Exception.Message
    }
  }
} finally {
  $word.Quit([ref]$false)
  [void][System.Runtime.InteropServices.Marshal]::ReleaseComObject($word)
}



