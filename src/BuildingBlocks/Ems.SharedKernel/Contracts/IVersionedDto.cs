namespace Ems.SharedKernel.Contracts;

/// <summary>DTO mang <c>Row_Version</c> (base64). API trả giá trị này trong header ETag.</summary>
public interface IVersionedDto
{
    string RowVersion { get; }
}
