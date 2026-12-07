namespace DeckSecoSeco;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Duas instâncias disputariam a mesma pasta de dados do WebView2.
        using var mutex = new Mutex(true, "DeckSecoSeco.SingleInstance", out bool created);
        if (!created)
        {
            MessageBox.Show("O Deck SecoSeco já está aberto (veja a bandeja do sistema se estiver em modo AFK).",
                "Deck SecoSeco", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
