namespace Ems.Tools.ModelGen.Model;

/// <summary>Quy tắc đặt tên của SPEC.md (mục "Quy tắc đặt tên") – KT-03 đề xuất rút gọn.</summary>
public static class Naming
{
    /// <summary>Equipment_Certificate → EquipmentCertificate.</summary>
    public static string ClassName(string entity) => entity.Replace("_", string.Empty, StringComparison.Ordinal);

    /// <summary>
    /// Bỏ tiền tố <c>&lt;Entity&gt;_</c> rồi bỏ dấu gạch dưới:
    /// Equipment_Certificate_Valid_Until_At → ValidUntilAt; Document_Version_Version_Number → VersionNumber;
    /// Previous_Certificate_ID → PreviousCertificateId; khóa chính → Id; Company_ID → CompanyId.
    /// </summary>
    public static string PropertyName(EntityDef entity, FieldDef field)
    {
        if (field.IsPrimaryKey) return "Id";
        if (field.Name == "Company_ID") return "CompanyId";

        var name = field.Name;
        var prefix = entity.Name + "_";
        if (name.StartsWith(prefix, StringComparison.Ordinal) && name.Length > prefix.Length) name = name[prefix.Length..];
        return Pascal(name);
    }

    public static string Pascal(string snake) =>
        string.Concat(snake.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part == "ID" ? "Id" : char.ToUpperInvariant(part[0]) + part[1..]));
}

/// <summary>Kiểu SQL Server của sổ 06 và kiểu C# tương ứng (SPEC.md "Quy đổi kiểu").</summary>
public sealed record SqlType(string Name, int? Length, int? Precision, int? Scale)
{
    public bool IsMax => Length == -1;
    public bool IsString => Name is "nvarchar" or "varchar" or "char" or "nchar";
    public bool IsFixedLength => Name is "char" or "nchar";
    public bool IsAnsi => Name is "char" or "varchar";

    public string? ClrType => Name switch
    {
        "uniqueidentifier" => "Guid",
        "nvarchar" or "varchar" or "char" or "nchar" => "string",
        "datetimeoffset" => "DateTimeOffset",
        "date" => "DateOnly",
        "time" => "TimeOnly",
        "decimal" or "numeric" => "decimal",
        "int" => "int",
        "bigint" => "long",
        "bit" => "bool",
        "rowversion" => "byte[]",
        _ => null,
    };

    public static SqlType Parse(string raw)
    {
        var text = raw.Trim().ToLowerInvariant();
        var open = text.IndexOf('(');
        if (open < 0 || !text.EndsWith(')')) return new SqlType(text, null, null, null);

        var name = text[..open];
        var args = text[(open + 1)..^1].Split(',', StringSplitOptions.TrimEntries);
        return name switch
        {
            "nvarchar" or "varchar" or "char" or "nchar" => new SqlType(name, args[0] == "max" ? -1 : int.Parse(args[0]), null, null),
            "decimal" or "numeric" => new SqlType(name, null, int.Parse(args[0]), args.Length > 1 ? int.Parse(args[1]) : 0),
            _ => new SqlType(name, null, int.Parse(args[0]), null),
        };
    }
}
