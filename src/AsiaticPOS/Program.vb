Imports System.Runtime.InteropServices
Imports AsiaticPOS.Services
Imports AsiaticPOS.UI.Forms

''' <summary>
''' App entry point: login screen, then the main shell for that user.
''' Log out goes back to the login screen; closing either window exits.
''' </summary>
Public Module Program

    <DllImport("user32.dll")>
    Private Function SetProcessDPIAware() As Boolean
    End Function

    <STAThread>
    Public Sub Main()
        ' Crisp text at 125%/150% scaling instead of a blurry stretched bitmap.
        ' Sizes in code go through Theme.Dpi().
        If Environment.OSVersion.Version.Major >= 6 Then SetProcessDPIAware()

        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)

        Do
            Using login As New LoginForm()
                If login.ShowDialog() <> DialogResult.OK OrElse Not Session.IsSignedIn Then Exit Do
            End Using

            Dim main As New MainForm()
            Application.Run(main)
            Dim again = main.LoggedOut
            main.Dispose()
            Session.SignOut()
            If Not again Then Exit Do
        Loop
    End Sub

End Module
