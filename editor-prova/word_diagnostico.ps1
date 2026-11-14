# Diagnóstico: registra cada passo do Word num arquivo, para ver em qual chamada ele trava.
$log = 'C:\Dev\GEA\editor-prova\word-pdf\diagnostico.log'
New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
function L($m) { "$((Get-Date).ToString('HH:mm:ss'))  $m" | Out-File $log -Append -Encoding UTF8 }
Remove-Item $log -ErrorAction SilentlyContinue

L 'criando Word.Application'
$word = New-Object -ComObject Word.Application
L "criado: Word $($word.Version)"
$word.Visible = $false
$word.DisplayAlerts = 0
$word.Options.ConfirmConversions = $false
try {
  $caminho = 'C:\Dev\GEA\modelos-docx-reais\00_Orientacoes_de_Uso.docx'
  L 'Documents.Open'
  $doc = $word.Documents.Open([ref]$caminho, [ref]$false, [ref]$true, [ref]$false)
  L "aberto: $($doc.Name)"
  L "paginas (ComputeStatistics)..."
  $n = $doc.ComputeStatistics(2)
  L "paginas = $n"
  $pdf = 'C:\Dev\GEA\editor-prova\word-pdf\teste-00.pdf'
  L 'SaveAs2 para PDF'
  $doc.SaveAs2([ref]$pdf, [ref]17)
  L "PDF salvo: $(Test-Path $pdf)"
  $doc.Close([ref]$false)
  L 'fechado'
} catch {
  L "ERRO: $($_.Exception.Message)"
} finally {
  $word.Quit([ref]$false)
  L 'Word encerrado'
}
