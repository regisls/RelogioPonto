using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Ionic.Zip;

namespace RelogioPonto
{
    public partial class TimeAdvisor : Form
    {
        private readonly string AppDir;
        private readonly string ScriptPath;

        public TimeAdvisor()
        {
            InitializeComponent();
            string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            AppDir = Path.Combine(baseDir, "Folha Ponto");
            ScriptPath = Path.Combine(AppDir, "scripts", "analisar_ponto.py");
        }

        private void btnAnalisar_Click(object sender, EventArgs e)
        {
            int ano = dtpPeriodo.Value.Year;
            int mes = dtpPeriodo.Value.Month;

            if (!File.Exists(ScriptPath))
            {
                MessageBox.Show($"Script não encontrado:\n{ScriptPath}", "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // O script processa todos os arquivos da pasta que recebe, então ele roda
            // em uma pasta temporária que contém somente o mês escolhido.
            string pastaTemp = Path.Combine(Path.GetTempPath(), $"RelogioPonto_{ano}{mes:00}_{Guid.NewGuid():N}");

            try
            {
                Directory.CreateDirectory(pastaTemp);

                if (!PrepararArquivosMes(ano, mes, pastaTemp))
                    return;

                Cursor = Cursors.WaitCursor;
                btnAnalisar.Enabled = false;

                ExecutarScript(pastaTemp);

                LimparTabela();
                rtbAlertas.Clear();
                CarregarResultados(pastaTemp, ano, mes);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Erro ao analisar: {ex.Message}", "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
                btnAnalisar.Enabled = true;

                if (Directory.Exists(pastaTemp))
                    Directory.Delete(pastaTemp, recursive: true);
            }
        }

        private bool PrepararArquivosMes(int ano, int mes, string destino)
        {
            bool ehMesAtual = ano == DateTime.Now.Year && mes == DateTime.Now.Month;

            // 1. Tentar Ponto-YYYY-MM.zip diretamente na pasta principal
            string zipMensal = Path.Combine(AppDir, $"Ponto-{ano}-{mes:00}.zip");
            if (!ehMesAtual && File.Exists(zipMensal))
            {
                ExtrairZip(zipMensal, destino);
                return true;
            }

            // 2. Tentar os .txt diários ainda não arquivados (mês atual ou anterior)
            string[] arquivosDiarios = Directory.GetFiles(AppDir, $"Ponto-{ano}-{mes:00}-*.txt");
            if (arquivosDiarios.Length > 0)
            {
                foreach (string arquivo in arquivosDiarios)
                    File.Copy(arquivo, Path.Combine(destino, Path.GetFileName(arquivo)), true);
                return true;
            }

            // 3. Tentar dentro de Ponto-YYYY.zip (arquivo anual contendo zips mensais)
            string zipAnual = Path.Combine(AppDir, $"Ponto-{ano}.zip");
            if (File.Exists(zipAnual))
            {
                string zipMensalNome = $"Ponto-{ano}-{mes:00}.zip";

                using (var zip = ZipFile.Read(zipAnual))
                {
                    var entrada = zip[zipMensalNome];
                    if (entrada == null)
                    {
                        MessageBox.Show(
                            $"Arquivo {zipMensalNome} não encontrado dentro de Ponto-{ano}.zip.",
                            "Dados não encontrados", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return false;
                    }
                    entrada.Extract(destino, ExtractExistingFileAction.OverwriteSilently);
                }

                // Extrair os .txt do zip mensal recém-extraído
                string zipMensalExtraido = Path.Combine(destino, zipMensalNome);
                ExtrairZip(zipMensalExtraido, destino);
                File.Delete(zipMensalExtraido);
                return true;
            }

            MessageBox.Show(
                $"Nenhum arquivo de ponto encontrado para {mes:00}/{ano}.\n\n" +
                $"Esperado: Ponto-{ano}-{mes:00}-DD.txt, Ponto-{ano}-{mes:00}.zip ou Ponto-{ano}.zip",
                "Dados não encontrados", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        private void ExtrairZip(string caminhoZip, string destino)
        {
            using (var zip = ZipFile.Read(caminhoZip))
            {
                foreach (var entrada in zip)
                    entrada.Extract(destino, ExtractExistingFileAction.OverwriteSilently);
            }
        }

        private void ExecutarScript(string pasta)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = $"\"{ScriptPath}\" \"{pasta}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
            };

            using (var proc = Process.Start(psi))
            {
                string erro = proc.StandardError.ReadToEnd();
                proc.WaitForExit();

                if (proc.ExitCode != 0 && !string.IsNullOrWhiteSpace(erro))
                    throw new Exception($"Script Python retornou erro:\n{erro}");
            }
        }

        private void CarregarResultados(string pasta, int ano, int mes)
        {
            string resumoPath = Path.Combine(pasta, $"Ponto-Resumo-{ano}-{mes:00}.txt");
            string alertasPath = Path.Combine(pasta, $"Ponto-Alertas-{ano}-{mes:00}.txt");

            if (!File.Exists(resumoPath))
            {
                MessageBox.Show("Nenhum resultado gerado para o período selecionado.",
                    "Dados não encontrados", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            PreencherTabela(File.ReadAllLines(resumoPath, Encoding.UTF8));
            File.Delete(resumoPath);

            if (File.Exists(alertasPath))
            {
                rtbAlertas.Text = File.ReadAllText(alertasPath, Encoding.UTF8);
                File.Delete(alertasPath);
            }
        }

        private void LimparTabela()
        {
            dgvResultados.Columns.Clear();
            btnCopiar.Enabled = false;
        }

        // O resumo é separado por TAB e a primeira linha contém os títulos das colunas.
        private void PreencherTabela(string[] linhas)
        {
            LimparTabela();
            if (linhas.Length == 0)
                return;

            foreach (string titulo in linhas[0].Split('\t'))
                dgvResultados.Columns.Add(titulo, titulo);

            for (int i = 1; i < linhas.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(linhas[i]))
                    dgvResultados.Rows.Add(linhas[i].Split('\t'));
            }

            dgvResultados.ClearSelection();
            btnCopiar.Enabled = dgvResultados.Rows.Count > 0;
        }

        private void btnCopiar_Click(object sender, EventArgs e)
        {
            try
            {
                Clipboard.SetDataObject(ObterTabelaParaCopia(), true);
            }
            catch (ExternalException)
            {
                MessageBox.Show("A área de transferência está em uso por outro programa. Tente novamente.",
                    "Erro", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // Tabela inteira com títulos; o Ctrl+C copia só as células selecionadas, sem títulos.
        private DataObject ObterTabelaParaCopia()
        {
            var modoOriginal = dgvResultados.ClipboardCopyMode;
            try
            {
                dgvResultados.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
                dgvResultados.SelectAll();
                return dgvResultados.GetClipboardContent();
            }
            finally
            {
                dgvResultados.ClipboardCopyMode = modoOriginal;
            }
        }
    }
}