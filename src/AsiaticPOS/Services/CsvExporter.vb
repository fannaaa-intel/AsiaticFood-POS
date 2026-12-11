Imports System.IO
Imports System.Text

Namespace Services

    ''' <summary>
    ''' Writes report tables as CSV (comma-separated, double quotes around every
    ''' field, UTF-8 with BOM so Excel shows ₱ and accents correctly).
    ''' Values that start with = + - @ are prefixed with ' so spreadsheets don't run them as formulas.
    ''' </summary>
    Public NotInheritable Class CsvExporter

        Private Sub New()
        End Sub

        Public Shared Sub Write(path As String, headers As IEnumerable(Of String), rows As IEnumerable(Of IEnumerable(Of String)))
            Dim sb As New StringBuilder()
            sb.AppendLine(String.Join(",", headers.Select(AddressOf Field)))
            For Each r In rows
                sb.AppendLine(String.Join(",", r.Select(AddressOf Field)))
            Next
            File.WriteAllText(path, sb.ToString(), New UTF8Encoding(True))
        End Sub

        Public Shared Function Field(value As String) As String
            Dim v = If(value, "")
            If v.Length > 0 AndAlso "=+-@".IndexOf(v(0)) >= 0 AndAlso Not IsNumber(v) Then v = "'" & v
            Return """" & v.Replace("""", """""") & """"
        End Function

        Private Shared Function IsNumber(v As String) As Boolean
            Dim d As Decimal
            Return Decimal.TryParse(v, Globalization.NumberStyles.Number, Globalization.CultureInfo.InvariantCulture, d)
        End Function

    End Class

End Namespace
