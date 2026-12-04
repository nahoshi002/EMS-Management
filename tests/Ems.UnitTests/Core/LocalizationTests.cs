using Ems.BuildingBlocks.Application.Validation;
using Ems.BuildingBlocks.Infrastructure.Localization;
using Ems.BuildingBlocks.Web.Http;
using Ems.Modules.Security.Application.Users;
using Ems.Modules.Security.Contracts;
using Ems.Modules.Security.Domain;
using Ems.Modules.Security.Domain.Users;
using Ems.SharedKernel.Results;
using Ems.UnitTests.Support;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.UnitTests.Core;

/// <summary>
/// Đa ngôn ngữ (ADR-0013, 2026-11-29): ngôn ngữ request từ Accept-Language, câu máy chủ dịch theo câu tiếng Việt gốc (en.json nhúng),
/// câu có tham số dịch lúc tạo, ngôn ngữ lưu theo tài khoản.
/// </summary>
public sealed class LocalizationTests
{
    static LocalizationTests() => Texts.UseProvider(EmsTextProvider.For(null));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("en", "en")]
    [InlineData("en-US,en;q=0.9", "en")]
    [InlineData("vi-VN,vi;q=0.9,en-US;q=0.8,en;q=0.7", "vi")]
    [InlineData("fr-FR,fr;q=0.9,en;q=0.5", "en")]
    [InlineData("en;q=0.3,vi;q=0.8", "vi")]
    [InlineData("fr,de", null)]
    public void Accept_language_picks_the_best_supported_language(string? header, string? expected) =>
        Assert.Equal(expected, Languages.FromAcceptLanguage(header));

    [Fact]
    public void Language_context_defaults_to_vietnamese_and_restores_after_scope()
    {
        Assert.Equal("vi", LanguageContext.Current);
        using (LanguageContext.Use("en"))
        {
            Assert.Equal("en", LanguageContext.Current);
            using (LanguageContext.Use("xx")) Assert.Equal("vi", LanguageContext.Current); // không hỗ trợ → tiếng Việt
            Assert.Equal("en", LanguageContext.Current);
        }
        Assert.Equal("vi", LanguageContext.Current);
    }

    [Fact]
    public void Texts_translate_by_vietnamese_source_and_fill_arguments()
    {
        Assert.Equal("Trường {0} là bắt buộc.", Texts.T("Trường {0} là bắt buộc."));
        using (LanguageContext.Use("en"))
        {
            Assert.Equal("Field name is required.", Texts.F("Trường {0} là bắt buộc.", "name"));
            Assert.Equal("Câu chưa có bản dịch", Texts.T("Câu chưa có bản dịch")); // thiếu bản dịch → giữ câu gốc
        }
        Assert.Equal("Trường name là bắt buộc.", Texts.F("Trường {0} là bắt buộc.", "name"));
    }

    [Fact]
    public void Problem_details_are_translated_to_the_request_language()
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        var error = Error.Validation("VALIDATION_FAILED", "Dữ liệu không hợp lệ.",
            new Dictionary<string, string[]> { ["code"] = ["Trường bắt buộc, không được để trống."] });

        var vi = ProblemFactory.Create(context, error);
        Assert.Equal("Dữ liệu không hợp lệ", vi.Title);
        Assert.Equal("Dữ liệu không hợp lệ.", vi.Detail);

        using (LanguageContext.Use("en"))
        {
            var en = ProblemFactory.Create(context, error);
            Assert.Equal("Invalid data", en.Title);
            Assert.Equal("The data is invalid.", en.Detail);
            Assert.Equal("VALIDATION_FAILED", en.Extensions["errorCode"]); // mã lỗi giữ nguyên
            var fields = Assert.IsAssignableFrom<IReadOnlyDictionary<string, string[]>>(en.Extensions["fieldErrors"]);
            Assert.Equal(["This field is required and cannot be empty."], fields["code"]);
        }
    }

    [Fact]
    public void Parameterised_errors_are_rendered_in_the_language_active_when_created()
    {
        Error created;
        using (LanguageContext.Use("en")) created = Ems.BuildingBlocks.Application.Errors.CommonErrors.NotFound("Equipment");
        Assert.Equal("Equipment was not found within your access scope.", created.Message);
        Assert.Equal("EQUIPMENT_NOT_FOUND", created.Code);
        Assert.Equal("Không tìm thấy Equipment trong phạm vi quyền.", Ems.BuildingBlocks.Application.Errors.CommonErrors.NotFound("Equipment").Message);
    }

    private sealed record Sample(string Name);

    private sealed class SampleValidator : AbstractValidator<Sample>
    {
        public SampleValidator() => RuleFor(x => x.Name).RequiredText(5);
    }

    [Fact]
    public void Validation_messages_follow_the_request_language_with_placeholders()
    {
        var validator = new SampleValidator();
        Assert.Equal("Trường Name là bắt buộc.", validator.Validate(new Sample("")).Errors[0].ErrorMessage);
        using (LanguageContext.Use("en"))
        {
            Assert.Equal("Field Name is required.", validator.Validate(new Sample("")).Errors[0].ErrorMessage);
            Assert.Equal("Field Name can be at most 5 characters.", validator.Validate(new Sample("abcdefgh")).Errors[0].ErrorMessage);
        }
    }

    [Fact]
    public async Task User_sets_own_language_and_me_returns_it()
    {
        var app = new TestApp();
        app.User.UserId = await app.Sec(async db =>
        {
            var user = User.Create(app.User.CompanyId, "toi", UserType.Employee, null, null);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });

        Assert.Equal("vi", (await app.Send(new GetCurrentUserQuery())).Value.Language); // chưa chọn → tiếng Việt
        Assert.Equal("en", (await app.Send(new SetMyLanguageCommand("en-US"))).Value);
        Assert.Equal("en", (await app.Send(new GetCurrentUserQuery())).Value.Language);
        Assert.Equal("vi", (await app.Send(new SetMyLanguageCommand("vi"))).Value);      // đổi lại: sửa dòng có sẵn, không thêm dòng
        Assert.Equal(1, await app.Sec(db => db.UserPreferences.CountAsync()));

        var invalid = await app.Send(new SetMyLanguageCommand("fr"));
        Assert.True(invalid.IsFailure);
        Assert.Equal(ErrorType.Validation, invalid.Error.Type);

        // Ngôn ngữ người nhận theo lô (Worker dùng khi tạo thông báo): tài khoản chưa chọn vắng mặt.
        var other = Guid.NewGuid();
        var languages = await app.WithScope(sp => sp.GetRequiredService<ISecurityModuleApi>().GetUserLanguagesAsync([app.User.UserId, other]));
        Assert.Equal("vi", languages[app.User.UserId]);
        Assert.False(languages.ContainsKey(other));
    }
}
