using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SkillHub.Web.IntegrationTests.Support;

namespace SkillHub.Web.IntegrationTests;

// 006 T048：POST /api/validate/upload（US3 情境 3、QA analyze F5）
public sealed class UploadApiTests : IDisposable
{
    private const string Valid = "---\nname: pr-check\nversion: 1.0.0\ndescription: 提交 PR 前執行檢查\nowner: \"@example-org/dev-team-a\"\ntargets: [claude]\n---\n# 指令\n";
    private readonly WebAppFactory _factory = new(WebAppFactory.Fx("seed"));

    public void Dispose() => _factory.Dispose();

    private static ByteArrayContent File(byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return file;
    }

    private static MultipartFormDataContent Form(params (string Field, string FileName, byte[] Bytes)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (field, name, bytes) in files)
        {
            form.Add(File(bytes), field, name);
        }

        return form;
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> UploadAsync(HttpContent content)
    {
        using var client = _factory.CreateClient();
        var response = await client.PostAsync("/api/validate/upload", content);
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
    }

    private static string ErrorCode(JsonElement body) => body.GetProperty("error").GetProperty("code").GetString()!;

    [Theory]
    [InlineData("SKILL.md")]
    [InlineData("notes.MD")]
    public async Task Md_files_are_validated_and_returned(string name)
    {
        var (status, body) = await UploadAsync(Form(("file", name, Encoding.UTF8.GetBytes(Valid))));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(name, body.GetProperty("fileName").GetString());
        Assert.Equal(Valid, body.GetProperty("content").GetString());
        Assert.True(body.GetProperty("result").GetProperty("passed").GetBoolean());
    }

    [Theory]
    [InlineData("C:\\Users\\someone\\SKILL.md")]
    [InlineData("../../etc/SKILL.md")]
    public async Task File_name_keeps_only_the_name(string name)
    {
        var (_, body) = await UploadAsync(Form(("file", name, Encoding.UTF8.GetBytes(Valid))));

        Assert.Equal("SKILL.md", body.GetProperty("fileName").GetString());
    }

    [Fact]
    public async Task Txt_is_400_sh_e203()
    {
        var (status, body) = await UploadAsync(Form(("file", "SKILL.txt", Encoding.UTF8.GetBytes(Valid))));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("SH-E203", ErrorCode(body));
        Assert.Equal("只接受副檔名為 .md 的單一文字檔", body.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task Two_files_are_400_sh_e203()
    {
        var bytes = Encoding.UTF8.GetBytes(Valid);
        var (status, body) = await UploadAsync(Form(("file", "a.md", bytes), ("file", "b.md", bytes)));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("SH-E203", ErrorCode(body));
    }

    [Fact]
    public async Task No_file_is_400_sh_e203()
    {
        var form = new MultipartFormDataContent { { new StringContent("x"), "note" } };
        var (status, body) = await UploadAsync(form);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("SH-E203", ErrorCode(body));
    }

    [Fact]
    public async Task Not_multipart_is_400_sh_e204()
    {
        var (status, body) = await UploadAsync(new StringContent(Valid, Encoding.UTF8, "text/markdown"));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("SH-E204", ErrorCode(body));
    }

    [Theory]
    [InlineData("big5")]
    [InlineData("utf16")]
    public async Task Non_utf8_files_are_e102_without_content(string kind)
    {
        byte[] bytes = kind == "big5"
            ? [.. "---\nname: "u8, 0xA4, 0xA4, 0xA4, 0xE5, .. "\n---\n"u8]
            : [0xFF, 0xFE, .. Encoding.Unicode.GetBytes(Valid)];

        var (status, body) = await UploadAsync(Form(("file", "SKILL.md", bytes)));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, body.GetProperty("content").ValueKind);
        Assert.Equal("SH-E102", body.GetProperty("result").GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task Empty_md_is_e101_with_empty_content()
    {
        var (status, body) = await UploadAsync(Form(("file", "SKILL.md", [])));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("", body.GetProperty("content").GetString());
        Assert.Equal("SH-E101", body.GetProperty("result").GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task Null_bytes_are_400_sh_e203()
    {
        var (status, body) = await UploadAsync(Form(("file", "SKILL.md", [.. Encoding.UTF8.GetBytes(Valid), 0x00])));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("SH-E203", ErrorCode(body));
    }

    [Fact]
    public async Task File_over_1_mib_is_413_sh_e202()
    {
        var bytes = Enumerable.Repeat((byte)'a', 1_048_577).ToArray();
        var (status, body) = await UploadAsync(Form(("file", "SKILL.md", bytes)));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, status);
        Assert.Equal("SH-E202", ErrorCode(body));
    }

    [Fact]
    public async Task Body_over_2_mib_is_413_sh_e202_not_500()
    {
        var bytes = Enumerable.Repeat((byte)'a', 3 * 1024 * 1024).ToArray();
        var (status, body) = await UploadAsync(Form(("file", "SKILL.md", bytes)));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, status);
        Assert.Equal("SH-E202", ErrorCode(body));
    }
}
