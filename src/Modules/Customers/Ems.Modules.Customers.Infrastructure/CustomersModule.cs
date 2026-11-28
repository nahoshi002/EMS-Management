using Ems.BuildingBlocks.Infrastructure.DataCorrection;
using Ems.BuildingBlocks.Application.Messaging;
using Ems.BuildingBlocks.Infrastructure;
using Ems.BuildingBlocks.Infrastructure.Persistence;
using Ems.BuildingBlocks.Web.Http;
using Ems.BuildingBlocks.Web.Modules;
using Ems.Modules.Customers.Application;
using Ems.Modules.Customers.Application.Care;
using Ems.Modules.Customers.Application.Opportunities;
using Ems.Modules.Customers.Application.Portal;
using Ems.Modules.Customers.Application.Profiles;
using Ems.Modules.Customers.Application.Reports;
using Ems.Modules.Customers.Contracts;
using Ems.Modules.Customers.Domain;
using Ems.Modules.Platform.Contracts;
using Ems.SharedKernel.Results;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Ems.Modules.Customers.Infrastructure
{
    /// <summary>CRM · Khách hàng. Endpoint theo danh mục API-CRM (sổ 06) và các tài nguyên đi kèm (UI-CRM-01..03).</summary>
    public sealed class CustomersModule : IModule
    {
        private const string Prefix = ModuleExtensions.ApiPrefix;

        public string Code => "CRM";

        public void AddServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddEmsDbContext<Persistence.CustomersDbContext>(configuration, Persistence.CustomersDbContext.SchemaName);
            services.AddDataCorrection<Persistence.CustomersDbContext>(); // công cụ quản trị dữ liệu (ADR-0009)
            services.AddScoped<ICustomersDbContext>(sp => sp.GetRequiredService<Persistence.CustomersDbContext>());
            services.AddCustomersApplication();
            services.AddOptions<CrmOptions>().Bind(configuration.GetSection(CrmOptions.SectionName));
            services.AddOptions<CareProgramOptions>().Bind(configuration.GetSection("Crm:CareProgram"));
            services.AddOptions<CareSurveyOptions>().Bind(configuration.GetSection("Crm:Survey"));
            services.AddScoped<BuildingBlocks.Infrastructure.Jobs.IScheduledJob, CareProgramJob>();
        }

        public void MapPublicEndpoints(IEndpointRouteBuilder app) => CareProgramEndpoints.MapPublic(app);

        public void MapEndpoints(IEndpointRouteBuilder api)
        {
            var customers = api.MapResource("Customer", "CRM");
            customers.MapGet("/", async ([AsParameters] CustomerListParameters p, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListCustomersQuery(p.ToPageRequest(), p.Status, p.Segment, p.OwnerUserId, p.Search, p.CreatedFrom), ct)).ToOk(http))
                .WithSummary("API-CRM-01 · Khách hàng trong phạm vi quyền (mặc định không gồm hồ sơ đã hợp nhất)");
            customers.MapPost("/", async (CreateCustomerRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateCustomerCommand(b.PartnerId, b.NewPartner, b.OwnerEmployeeId, b.Segment, b.ConfirmDuplicate), ct))
                    .ToCreated(http, x => $"{Prefix}/Customer/{x.Customer.Id}"))
                .WithSummary("API-CRM-02 · Hồ sơ nháp trên đối tác có sẵn hoặc mới; có thể trùng → 409 kèm danh sách (ConfirmDuplicate để vẫn tạo)");
            customers.MapGet("/Report", async ([FromQuery(Name = "From")] DateOnly from, [FromQuery(Name = "To")] DateOnly to,
                    [FromQuery(Name = "Segment")] string? segment, [FromQuery(Name = "Owner_User_ID")] Guid? owner,
                    [FromQuery(Name = "Format")] string? format, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    if (!ReportFiles.TryParse(format, out var file)) return ReportFiles.Invalid(http);
                    var result = await sender.Send(new GetCustomerReportQuery(from, to, segment, owner), ct);
                    if (file is null || result.IsFailure) return result.ToOk(http);
                    var document = CustomerReportDocument.Build(result.Value);
                    return ReportFiles.File(http, file.Value,
                        () => http.RequestServices.GetRequiredService<Ems.BuildingBlocks.Application.Exports.ITabularDocumentWriter>()
                            .Write(document, Ems.BuildingBlocks.Application.Exports.ExportFormat.Csv),
                        () => document, $"bao-cao-khach-hang-{result.Value.From:yyyyMMdd}");
                })
                .Produces<CustomerReportDto>()
                .WithSummary("API-CRM-06 · Mới, duy trì, cơ hội, chất lượng chăm sóc – ghi rõ kỳ và tập khách hàng được tính (Format=json|csv|xlsx|pdf)");
            customers.MapGet("/Duplicates", async ([FromQuery(Name = "Tax_Number")] string? tax, [FromQuery(Name = "Email")] string? email,
                    [FromQuery(Name = "Phone")] string? phone, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new FindDuplicatesQuery(tax, email, phone), ct)).ToOk(http))
                .WithSummary("FR-CRM-001 · Hồ sơ có thể trùng theo mã số thuế, email, điện thoại");
            customers.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetCustomerQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("API-CRM-03 · Chi tiết: đối tác, người liên hệ, hợp đồng (DOC), công nợ phải thu (chỉ khi có quyền FIN)");
            customers.MapPatch("/{id:guid}", (Guid id, UpdateCustomerRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateCustomerCommand(id, v, b.OwnerEmployeeId, b.Segment), ct))
                .WithSummary("API-CRM-04 · Người phụ trách, nhóm khách hàng (If-Match)");
            customers.MapPost("/{id:guid}/Submit", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    Accepted(http, await sender.Send(new SubmitCustomerCommand(id), ct)))
                .WithSummary("API-CRM-05 · Trình hồ sơ nháp qua SYS (202); duyệt → Active");
            customers.MapPost("/{id:guid}/Deactivate", (Guid id, CustomerReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetCustomerActiveCommand(id, v, false, b.Reason), ct))
                .WithSummary("Ngừng chăm sóc khách hàng (If-Match, lý do)");
            customers.MapPost("/{id:guid}/Activate", (Guid id, CustomerReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetCustomerActiveCommand(id, v, true, b.Reason), ct))
                .WithSummary("Dùng lại hồ sơ đã ngừng (If-Match, lý do)");
            customers.MapPost("/{id:guid}/Merge", (Guid id, MergeCustomerRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new MergeCustomerCommand(id, v, b.MergedCustomerId, b.Reason), ct))
                .WithSummary("FR-CRM-001 · Hợp nhất hồ sơ trùng vào hồ sơ này (quyền riêng, If-Match, lý do)");
            customers.MapPost("/{id:guid}/Contact", async (Guid id, SaveContactRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateContactCommand(id, b.Name, b.Email, b.Phone, b.ConfirmDuplicate), ct))
                    .ToCreated(http, x => $"{Prefix}/Contact/{x.Id}"))
                .WithSummary("FR-CRM-001 · Thêm người liên hệ (cảnh báo trùng email/điện thoại)");
            customers.MapGet("/{id:guid}/Opportunity", async (Guid id, [FromQuery(Name = "Status")] OpportunityStatus? status, ISender sender,
                    HttpContext http, CancellationToken ct) => (await sender.Send(new ListOpportunitiesQuery(id, status), ct)).ToOk(http))
                .WithSummary("UI-CRM-02 · Cơ hội của khách hàng (kèm lý do kết thúc)");
            customers.MapPost("/{id:guid}/Opportunity", async (Guid id, SaveOpportunityRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateOpportunityCommand(id, b.Name, b.Stage, b.ExpectedAmount, b.Probability, b.ExpectedCloseDate), ct))
                    .ToCreated(http, x => $"{Prefix}/Opportunity/{x.Opportunity.Id}"))
                .WithSummary("FR-CRM-004 · Cơ hội (giai đoạn theo danh mục cấu hình)");
            customers.MapGet("/{id:guid}/Interaction", async (Guid id, [FromQuery(Name = "From")] DateTimeOffset? from,
                    [FromQuery(Name = "To")] DateTimeOffset? to, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListInteractionsQuery(id, from, to), ct)).ToOk(http))
                .WithSummary("FR-CRM-003 · Lịch sử tương tác (gồm email EML tự ghi)");
            customers.MapPost("/{id:guid}/Interaction", async (Guid id, RecordInteractionRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new RecordInteractionCommand(id, b.ContactId, b.Type, b.OccurredAt, b.Result, b.NextAction), ct))
                    .ToCreated(http, _ => $"{Prefix}/Customer/{id}/Interaction"))
                .WithSummary("FR-CRM-003 · Ghi tương tác (chủ trì = người ghi) và việc tiếp theo nếu cần");
            customers.MapPost("/{id:guid}/Care_Task", async (Guid id, CreateCareTaskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new CreateCareTaskCommand(id, b.Title, b.OwnerEmployeeId, b.DueAt), ct))
                    .ToCreated(http, x => $"{Prefix}/Customer_Care_Task/{x.Id}"))
                .WithSummary("FR-CRM-007 · Lập lịch chăm sóc (người chịu trách nhiệm, hạn)");

            customers.MapGet("/{id:guid}/Portal_Account", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListPortalAccountsQuery(id), ct)).ToOk(http))
                .WithSummary("Cổng EXT · Tài khoản cổng của người liên hệ thuộc khách hàng (kể cả đã thu hồi)");

            var portalAccounts = api.MapResource("Contact_Portal_Account", "CRM");
            portalAccounts.MapPost("/", async (GrantPortalAccountRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GrantPortalAccountCommand(b.ContactId, b.LoginName), ct))
                    .ToCreated(http, x => $"{Prefix}/Contact_Portal_Account/{x.Account.Id}"))
                .WithSummary("Cổng EXT · Cấp tài khoản cổng (tài khoản loại Partner đang hoạt động) cho người liên hệ của khách hàng Active");
            portalAccounts.MapPost("/{id:guid}/Revoke", (Guid id, CustomerReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new RevokePortalAccountCommand(id, v, b.Reason), ct))
                .WithSummary("Cổng EXT · Thu hồi tài khoản cổng (If-Match, lý do)");

            api.MapResource("Portal", "CRM").MapGet("/Profile", async (ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetPortalProfileQuery(), ct)).ToOk(http))
                .WithSummary("Cổng EXT · Thông tin tổ chức và người liên hệ của chính mình (chỉ đọc)");

            customers.MapPost("/{id:guid}/Message", async (Guid id, SendCareMessageRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new SendCareMessageCommand(id, b.Channel, b.ContactIds ?? [], b.Body ?? "", b.ZaloTemplateId), ct)).ToOk(http))
                .WithSummary("Chăm sóc · Gửi tin SMS / Zalo OA / Zalo mẫu (ZBS) tới người liên hệ đã đồng ý ({{Contact_Name}}, {{Customer_Name}}) – kết quả từng người");

            var followers = api.MapResource("Zalo_Follower", "CRM");
            followers.MapGet("/", async ([Microsoft.AspNetCore.Mvc.FromQuery(Name = "Search")] string? search, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new Application.Care.ListZaloFollowersQuery(search), ct)).ToOk(http))
                .Produces<IReadOnlyList<ZaloFollowerDto>>()
                .WithSummary("Người dùng Zalo quan tâm / tương tác với OA (500 gần nhất) và người liên hệ đã gắn");
            followers.MapGet("/Template_Options", async (ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new Application.Care.ListZaloTemplateOptionsQuery(), ct)).ToOk(http))
                .Produces<IReadOnlyList<Ems.Modules.Communication.Contracts.ZaloTemplateOption>>()
                .WithSummary("Mẫu ZBS để chọn khi gửi tin chăm sóc / chương trình chăm sóc (tên, đơn giá, dùng được chưa)");
            followers.MapPost("/{userId}/Link", async (string userId, LinkZaloFollowerRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new Application.Care.LinkZaloFollowerCommand(userId, b.ContactId), ct)).ToOk(http))
                .Produces<ZaloFollowerDto>()
                .WithSummary("Gắn người dùng Zalo vào người liên hệ (ContactId trống = bỏ gắn)");
            followers.MapPost("/{userId}/Request_Info", async (string userId, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new Application.Care.RequestZaloUserInfoCommand(userId), ct)).ToOk(http))
                .Produces<ZaloFollowerDto>()
                .WithSummary("Gửi mẫu Zalo 'yêu cầu chia sẻ thông tin' (người dùng gửi số điện thoại → tự gắn người liên hệ trùng số)");
            customers.MapGet("/{id:guid}/Message", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListCustomerMessagesQuery(id), ct)).ToOk(http))
                .WithSummary("Chăm sóc · Tin SMS / Zalo đã gửi tới người liên hệ của khách hàng");

            CareProgramEndpoints.Map(api);

            var contacts = api.MapResource("Contact", "CRM");
            contacts.MapGet("/{id:guid}/Care", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetContactCareQuery(id), ct)).ToOk(http))
                .WithSummary("Chăm sóc · Ngày sinh, Zalo, đồng ý nhận tin theo kênh (hiện hành + lịch sử)");
            contacts.MapPut("/{id:guid}/Care_Detail", async (Guid id, SaveContactDetailRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new SaveContactDetailCommand(id, b.BirthDate, b.ZaloUserId), ct)).ToOk(http))
                .WithSummary("Chăm sóc · Ngày sinh, Zalo user id");
            contacts.MapPost("/{id:guid}/Consent", async (Guid id, RecordConsentRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new RecordConsentCommand(id, b.Channel, b.Granted, b.Source), ct)).ToOk(http))
                .WithSummary("Chăm sóc · Ghi nhận đồng ý / từ chối nhận tin theo kênh (giữ lịch sử)");
            contacts.MapPatch("/{id:guid}", (Guid id, SaveContactRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateContactCommand(id, v, b.Name, b.Email, b.Phone, b.ConfirmDuplicate), ct))
                .WithSummary("Sửa người liên hệ (If-Match)");
            contacts.MapPost("/{id:guid}/Deactivate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetContactActiveCommand(id, v, false), ct))
                .WithSummary("Ngừng dùng người liên hệ (If-Match)");
            contacts.MapPost("/{id:guid}/Activate", (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new SetContactActiveCommand(id, v, true), ct))
                .WithSummary("Dùng lại người liên hệ (If-Match)");

            var opportunities = api.MapResource("Opportunity", "CRM");
            opportunities.MapGet("/{id:guid}", async (Guid id, ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new GetOpportunityQuery(id), ct)).ToOkWithETag(http))
                .WithSummary("Chi tiết cơ hội");
            opportunities.MapPatch("/{id:guid}", (Guid id, SaveOpportunityRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateOpportunityCommand(id, v, b.Name, b.Stage, b.ExpectedAmount, b.Probability,
                        b.ExpectedCloseDate), ct))
                .WithSummary("CL11 Opportunity_Change_Stage · Sửa cơ hội đang mở (If-Match)");
            opportunities.MapPost("/{id:guid}/Close", (Guid id, CloseOpportunityRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CloseOpportunityCommand(id, v, b.Outcome, b.Reason), ct))
                .WithSummary("FR-CRM-004 · Kết thúc Won/Lost/Cancelled kèm lý do (If-Match)");

            var tasks = api.MapResource("Customer_Care_Task", "CRM");
            tasks.MapGet("/", async ([FromQuery(Name = "Customer_ID")] Guid? customerId, [FromQuery(Name = "Owner_User_ID")] Guid? owner,
                    [FromQuery(Name = "Status")] CustomerCareTaskStatus? status, [FromQuery(Name = "Due_Before")] DateTimeOffset? dueBefore,
                    ISender sender, HttpContext http, CancellationToken ct) =>
                    (await sender.Send(new ListCareTasksQuery(customerId, owner, status, dueBefore), ct)).ToOk(http))
                .WithSummary("UI-CRM-03 · Lịch chăm sóc (mặc định việc của mình)");
            tasks.MapPatch("/{id:guid}", (Guid id, UpdateCareTaskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new UpdateCareTaskCommand(id, v, b.Title, b.OwnerEmployeeId, b.DueAt), ct))
                .WithSummary("Đổi nội dung, người chịu trách nhiệm, hạn (If-Match; đổi hạn ghi Audit_Log)");
            tasks.MapPost("/{id:guid}/Complete", async (Guid id, CompleteCareTaskRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                {
                    var version = ETag.ReadIfMatch(http.Request);
                    if (version.IsFailure) return ProblemFactory.ToResult(http, version.Error);
                    return (await sender.Send(new CompleteCareTaskCommand(id, version.Value, b.ContactId, b.Type, b.OccurredAt, b.Result, b.NextAction), ct))
                        .ToOk(http);
                })
                .WithSummary("FR-CRM-007 · Hoàn thành bằng tương tác kết quả phản hồi (If-Match)");
            tasks.MapPost("/{id:guid}/Cancel", (Guid id, CustomerReasonRequest b, ISender sender, HttpContext http, CancellationToken ct) =>
                    sender.SendVersionedAsync(http, v => new CancelCareTaskCommand(id, v, b.Reason), ct))
                .WithSummary("Hủy việc chăm sóc (If-Match, lý do)");
        }

        private static Microsoft.AspNetCore.Http.HttpResults.Results<Microsoft.AspNetCore.Http.HttpResults.Accepted<WorkflowInstanceDto>, Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult> Accepted(HttpContext http, Result<WorkflowInstanceDto> result) =>
        result.ToAccepted(http, x => $"{ModuleExtensions.ApiPrefix}/Workflow_Instance/{x.Id}");
    }

    internal sealed class CustomerListParameters : PageQueryParameters
    {
        [FromQuery(Name = "Status")] public CustomerStatus? Status { get; set; }
        [FromQuery(Name = "Segment")] public string? Segment { get; set; }
        [FromQuery(Name = "Owner_User_ID")] public Guid? OwnerUserId { get; set; }
        [FromQuery(Name = "Created_From")] public DateOnly? CreatedFrom { get; set; }
    }
}

namespace Ems.Modules.Customers.Infrastructure.Persistence
{
    /// <summary>Schema Customer (CRM): khách hàng, người liên hệ, cơ hội, tương tác (+ bảng mở rộng Customer_Care_Task).</summary>
    public sealed class CustomersDbContext(DbContextOptions<CustomersDbContext> options, EmsDbContextServices services)
        : EmsDbContext(options, services), ICustomersDbContext
    {
        public const string SchemaName = "Customer";

        public override string Schema => SchemaName;

        public DbSet<Customer> Customers => Set<Customer>();
        public DbSet<Contact> Contacts => Set<Contact>();
        public DbSet<Opportunity> Opportunities => Set<Opportunity>();
        public DbSet<Interaction> Interactions => Set<Interaction>();
        public DbSet<CustomerCareTask> CustomerCareTasks => Set<CustomerCareTask>();
        public DbSet<ContactPortalAccount> ContactPortalAccounts => Set<ContactPortalAccount>();
        public DbSet<ContactConsent> ContactConsents => Set<ContactConsent>();
        public DbSet<ContactDetail> ContactDetails => Set<ContactDetail>();
        public DbSet<CustomerSegmentRule> CustomerSegmentRules => Set<CustomerSegmentRule>();
        public DbSet<CareProgram> CarePrograms => Set<CareProgram>();
        public DbSet<CareProgramRun> CareProgramRuns => Set<CareProgramRun>();
        public DbSet<SurveyInvitation> SurveyInvitations => Set<SurveyInvitation>();

        public async Task<IReadOnlyList<AuditTrailEntry>> ReadAuditAsync(string resourceType, string action, IReadOnlyCollection<Guid> resourceIds,
            CancellationToken cancellationToken)
        {
            var ids = resourceIds.Select(id => (Guid?)id).ToList();
            return await AuditLogs.AsNoTracking()
                .Where(a => a.ResourceType == resourceType && a.Action == action && ids.Contains(a.ResourceId))
                .Select(a => new AuditTrailEntry(a.ResourceId!.Value, a.Action, a.BeforeAfter, a.OccurredAt)).ToListAsync(cancellationToken);
        }

        protected override void ConfigureModel(ModelBuilder modelBuilder) => modelBuilder.ApplyConfigurationsFromAssembly(typeof(CustomersDbContext).Assembly);
    }

    public sealed class CustomersDbContextDesignTimeFactory : DesignTimeDbContextFactoryBase<CustomersDbContext>
    {
        protected override string Schema => CustomersDbContext.SchemaName;

        protected override CustomersDbContext Create(DbContextOptions<CustomersDbContext> options, EmsDbContextServices services) => new(options, services);
    }

    internal sealed partial class CustomerConfiguration
    {
        // FR-CRM-002: một đối tác một vai trò khách hàng (trừ hồ sơ đã hợp nhất) – hai lệnh tạo song song → một bên 409.
        partial void ConfigureCustom(EntityTypeBuilder<Customer> builder) =>
            builder.HasCompanyUniqueIndex(nameof(Customer.PartnerId)).HasFilter("[Customer_Status] <> N'Merged'");
    }

    internal sealed partial class InteractionConfiguration
    {
        // FR-CRM-006: một thư EML ghi một tương tác (Outbox giao lại không ghi trùng).
        partial void ConfigureCustom(EntityTypeBuilder<Interaction> builder) =>
            builder.HasCompanyUniqueIndex(nameof(Interaction.EmailMessageId)).HasFilter("[Email_Message_ID] IS NOT NULL");
    }

    internal sealed partial class ContactPortalAccountConfiguration
    {
        // Cổng EXT: một tài khoản và một người liên hệ chỉ có một liên kết đang dùng (hai lệnh cấp song song → một bên 409).
        partial void ConfigureCustom(EntityTypeBuilder<ContactPortalAccount> builder)
        {
            builder.HasCompanyUniqueIndex(nameof(ContactPortalAccount.UserId)).HasFilter("[Contact_Portal_Account_Status] = N'Active'");
            builder.HasCompanyUniqueIndex(nameof(ContactPortalAccount.ContactId)).HasFilter("[Contact_Portal_Account_Status] = N'Active'");
        }
    }

    internal sealed partial class ContactConfiguration
    {
        // FR-CRM-001: tra trùng theo email người liên hệ.
        partial void ConfigureCustom(EntityTypeBuilder<Contact> builder) => builder.HasIndex(x => x.Email);
    }
}

namespace Ems.Modules.Customers.Infrastructure.Persistence
{
    internal sealed partial class ContactDetailConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<ContactDetail> builder) => builder.HasCompanyUniqueIndex(nameof(ContactDetail.ContactId));
    }

    internal sealed partial class ContactConsentConfiguration
    {
        partial void ConfigureCustom(EntityTypeBuilder<ContactConsent> builder) => builder.HasIndex(x => new { x.CompanyId, x.ContactId, x.Channel, x.RecordedAt });
    }
}
