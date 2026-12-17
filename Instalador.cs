// SandLite-Instalador: um único .exe com o SandLite e o motor dentro.
// Copia tudo para Arquivos de Programas\SandLite e chama "SandLite.exe --pos-instalar",
// que instala o motor, cria os atalhos e registra o desinstalador no Windows.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SandLiteInstalador
{
    class Instalador : Form
    {
        static readonly string Dir = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? @"C:\Program Files", "SandLite");
        Label info;
        CheckBox desktop;
        Button go;
        bool done, failed;

        Instalador()
        {
            Text = "Instalar SandLite";
            Font = new Font("Segoe UI", 9.5f);
            ClientSize = new Size(420, 260);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var pic = new PictureBox { Left = 20, Top = 20, Width = 64, Height = 64, SizeMode = PictureBoxSizeMode.Zoom };
            try { pic.Image = new Icon(Icon, 64, 64).ToBitmap(); } catch { }
            Controls.Add(pic);
            Controls.Add(new Label { Text = "SandLite", Left = 100, Top = 22, AutoSize = true, Font = new Font("Segoe UI", 16f, FontStyle.Bold) });
            info = new Label { Text = "Rode uma segunda Steam (ou qualquer programa) isolada, ao mesmo tempo que a normal.\n\nSerá instalado em " + Dir, Left = 100, Top = 60, Width = 305, Height = 130 };
            Controls.Add(info);
            desktop = new CheckBox { Text = "Criar atalho na área de trabalho", Left = 20, Top = 216, Width = 240, Checked = true };
            Controls.Add(desktop);
            go = new Button { Text = "Instalar", Left = 300, Top = 210, Width = 104, Height = 34 };
            go.Click += delegate { if (failed) Close(); else if (done) { Open(); Close(); } else Install(); };
            Controls.Add(go);
            AcceptButton = go;
        }

        void Install()
        {
            go.Enabled = false; desktop.Enabled = false;
            info.Text = "Instalando...";
            Refresh();
            try
            {
                foreach (var p in Process.GetProcessesByName("SandLite")) try { p.Kill(); p.WaitForExit(3000); } catch { }

                // se o motor do SandLite já está rodando de verdade (atualização), os arquivos dele estão em uso: mantém.
                // Só o registro do serviço não basta: ele pode ter sobrado de uma instalação cujos arquivos sumiram.
                var motor = Path.Combine(Dir, "Motor");
                var engineRunning = ServiceRunning("SbieSvc")
                    && File.Exists(Path.Combine(motor, "SbieDrv.sys")) && File.Exists(Path.Combine(motor, "Start.exe"));

                var asm = Assembly.GetExecutingAssembly();
                foreach (var name in asm.GetManifestResourceNames())
                {
                    if (!name.StartsWith("f:")) continue;
                    var rel = name.Substring(2).Replace('/', '\\');
                    var isMotor = rel.StartsWith("Motor\\", StringComparison.OrdinalIgnoreCase);
                    if (engineRunning && isMotor) continue;
                    var dst = Path.Combine(Dir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    try
                    {
                        using (var s = new System.IO.Compression.GZipStream(asm.GetManifestResourceStream(name), System.IO.Compression.CompressionMode.Decompress))
                        using (var o = File.Create(dst)) s.CopyTo(o);
                    }
                    catch (IOException) { if (!(isMotor && File.Exists(dst))) throw; } // arquivo do motor em uso: fica o que já está lá
                }

                // confere se os arquivos do motor ficaram mesmo no disco (antivírus pode apagar na hora)
                var missing = new[] { "SbieDrv.sys", "Start.exe", "KmdUtil.exe", "SbieSvc.exe" }
                    .Where(f => !File.Exists(Path.Combine(motor, f))).ToArray();
                if (missing.Length > 0)
                {
                    info.Text = "Faltam arquivos do motor em " + motor + ":\n" + string.Join(", ", missing)
                        + "\n\nProvavelmente o antivírus apagou. Veja o Histórico de proteção do Windows Defender, libere a pasta e instale de novo.";
                    go.Text = "Fechar"; go.Enabled = true; failed = true;
                    return;
                }

                var exe = Path.Combine(Dir, "SandLite.exe");
                var post = Process.Start(new ProcessStartInfo(exe, "--pos-instalar" + (desktop.Checked ? "" : " --sem-atalho")) { UseShellExecute = false });
                post.WaitForExit();
                if (post.ExitCode != 0)
                {
                    info.Text = ErrorText(post.ExitCode) + "\n\nLog: C:\\ProgramData\\SandLite\\motor.log";
                    go.Text = "Fechar"; go.Enabled = true; failed = true;
                    return;
                }
                info.Text = "Pronto! O SandLite está instalado.\n\nPara remover depois: Configurações > Aplicativos > SandLite, ou o botão \"Desinstalar SandLite\" dentro do app.";
                go.Text = "Abrir SandLite"; go.Enabled = true; done = true;
            }
            catch (Exception ex)
            {
                info.Text = "Erro: " + ex.Message;
                go.Text = "Tentar de novo"; go.Enabled = true; desktop.Enabled = true;
            }
        }

        static bool ServiceRunning(string name)
        {
            try { using (var sc = new System.ServiceProcess.ServiceController(name)) return sc.Status == System.ServiceProcess.ServiceControllerStatus.Running; }
            catch { return false; } // serviço não existe
        }

        // códigos de saída do "SandLite.exe --pos-instalar" (Engine.Install / Setup.PostInstall)
        static string ErrorText(int code)
        {
            switch (code)
            {
                case 3: return "Os arquivos do motor não foram encontrados na pasta de instalação (código 3). Provavelmente o antivírus apagou: veja o Histórico de proteção do Windows Defender.";
                case 4: return "O Windows não aceitou o driver do motor (código 4).";
                case 5: return "Não consegui registrar o serviço do motor (código 5).";
                case 6: return "O serviço do motor não iniciou (código 6). Reinicie o PC e instale de novo.";
                case 7: return "Sobrou o registro de uma instalação antiga do motor, que só sai depois de reiniciar (código 7).\nReinicie o PC e rode este instalador de novo.";
                case 8: return "Já existe outro Sandboxie/motor registrado no Windows apontando para outra pasta, sem os arquivos (código 8).\nDesinstale o Sandboxie antigo, reinicie o PC e instale de novo.";
                case 9: return "O motor foi instalado, mas o Start.exe não foi encontrado depois (código 9). Provavelmente o antivírus apagou.";
                default: return "O motor de isolamento não instalou (código " + code + ").";
            }
        }

        // abre pelo Explorer para o app não rodar como administrador
        void Open()
        {
            try { Process.Start("explorer.exe", "\"" + Path.Combine(Dir, "SandLite.exe") + "\""); } catch { }
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.Run(new Instalador());
        }
    }
}
