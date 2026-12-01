namespace Duyin;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, @"Local\Duyin.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("Duyin は既に起動しています。タスクトレイを確認してください。",
                "Duyin", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        // フックのイベントを UI スレッドへ戻すため、ApplicationContext 生成前に同期コンテキストを設定する
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        Application.Run(new TrayContext());
    }
}
