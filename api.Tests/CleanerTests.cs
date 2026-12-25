using System.Text;
using Bpm.Api.Import;

namespace Bpm.Api.Tests;

/// <summary>各國檔案的寫法。</summary>
public class CleanerTests
{
    [Theory]
    [InlineData("21-Jun-07", "2007-06-21")] [InlineData("2012年4月1日", "2012-04-01")] [InlineData("令和5年4月1日", "2023-04-01")] [InlineData("R5.4.1", "2023-04-01")] [InlineData("平成元年1月8日", "1989-01-08")]
    [InlineData("2019. 4. 13.", "2019-04-13")] [InlineData("2019년 4월 13일", "2019-04-13")] [InlineData("01.04.2021", "2021-04-01")] [InlineData("113/3/1", "2024-03-01")]
    [InlineData("2023-14-03", null)] [InlineData("31.02.2021", null)] [InlineData("03/04/2024", null)]
    public void Dates(string text, string? expect) => Assert.Equal(expect, Cleaner.Date(text)?.ToString("yyyy-MM-dd"));

    [Theory]
    [InlineData("Prénom", "prenom")] [InlineData("Date d’embauche *", "datedembauche")] [InlineData("MANAGER_ID", "managerid")] [InlineData("사원번호", "사원번호")]
    public void Headers(string text, string expect) => Assert.Equal(expect, Cleaner.Header(text));

    [Theory]
    [InlineData(950, "員工編號,姓名\n1,王小明")] [InlineData(54936, "工号,姓名,部门\n1,陈霞,技术部")] [InlineData(932, "社員番号,氏名\n1,山田")] [InlineData(949, "사번,이름\n1,정하윤")] [InlineData(1252, "Matricule,Prénom\n1,Élodie")]
    public void Encoding_is_guessed_from_the_headers(int page, string csv)
    {
        SheetReader.Read("x.csv", "a"u8.ToArray()); // 註冊編碼
        var words = new[] { "員工編號", "姓名", "工号", "部门", "社員番号", "氏名", "사번", "이름", "matricule", "prenom" }.ToHashSet();
        var rows = SheetReader.ReadAll("x.csv", Encoding.GetEncoding(page).GetBytes(csv), words)[0].Rows;
        Assert.Equal(csv, string.Join('\n', rows.Select(r => string.Join(',', r))));
    }
}
