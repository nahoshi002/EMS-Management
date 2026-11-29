using Microsoft.OpenApi;

namespace Ems.Api.Auth;

public static class OpenApiSetup
{
    /// <summary>OpenAPI có khai báo Bearer để thử API bằng Scalar.</summary>
    public static IServiceCollection AddEmsOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(options => options.AddSchemaTransformer((schema, context, _) =>
        {
            NormalizeScalarTypes(schema, Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) is not null);
            return Task.CompletedTask;
        }).AddDocumentTransformer((document, _, _) =>
        {
            document.Info.Title = "EMS NAH Management API";
            document.Info.Version = "v1";
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Dev: lấy token tại POST /api/v1/Auth/Dev-Token",
            };
            document.Security ??= [];
            document.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] });
            return Task.CompletedTask;
        }));

    /// <summary>
    /// Chuẩn hóa kiểu để sinh mã client (openapi-typescript) đúng với JSON thực tế API trả về:
    /// DateTimeOffset được xuất chỉ có <c>format: date-time</c> (thiếu <c>type</c>, mất cả <c>null</c> khi là
    /// <c>DateTimeOffset?</c>) → thêm <c>type: string</c> (kèm <c>null</c> nếu nullable);
    /// số được xuất <c>integer|string</c> (do cho phép đọc số từ chuỗi) trong khi API luôn ghi ra số → bỏ <c>string</c>.
    /// </summary>
    internal static void NormalizeScalarTypes(OpenApiSchema schema, bool isNullableValueType)
    {
        if (schema.Type is null && schema.Format is "date-time" or "date" or "time" or "duration" or "uuid")
            schema.Type = isNullableValueType ? JsonSchemaType.String | JsonSchemaType.Null : JsonSchemaType.String;

        if (schema.Type is { } type && type.HasFlag(JsonSchemaType.String)
            && (type.HasFlag(JsonSchemaType.Integer) || type.HasFlag(JsonSchemaType.Number)))
        {
            schema.Type = type & ~JsonSchemaType.String;
            schema.Pattern = null;
        }
    }
}
