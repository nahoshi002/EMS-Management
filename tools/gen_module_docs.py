"""Sinh docs/modules/*.md và docs/diagrams/README.md từ mô hình EMS.

Chạy từ gốc repo: python tools/gen_module_docs.py docs/model docs
"""
import collections
import csv
import json
import os
import re
import sys

model_dir, docs_dir = sys.argv[1], sys.argv[2]

data = json.load(open(os.path.join(model_dir, "Model_Data_Excerpt.json"), encoding="utf-8"))
fks = list(csv.DictReader(open(os.path.join(model_dir, "Quan_he_khoa_ngoai.csv"), encoding="utf-8-sig")))
catalog = list(csv.DictReader(open(os.path.join(model_dir, "Danh_muc_so_do.csv"), encoding="utf-8-sig")))

entities = data["entities"]
fields_by_entity = collections.defaultdict(list)
for f in data["fields"]:
    fields_by_entity[f["entity"]].append(f)
module_of = {e["name"]: e["module"] for e in entities}

ORDER = ["ORG", "IAM", "HR", "TIME", "PAY", "FIN", "AST", "EQC", "INV", "PUR",
         "DOC", "CER", "TRN", "PRJ", "RSK", "CRM", "CASE", "EML", "SYS"]

NAMES = {
    "ORG": "Cơ cấu tổ chức", "IAM": "Người dùng và phân quyền", "HR": "Hồ sơ nhân sự",
    "TIME": "Chấm công và nghỉ phép", "PAY": "Tiền lương", "FIN": "Ngân sách, thanh toán, công nợ",
    "AST": "Tài sản và thiết bị", "EQC": "Kiểm định, hiệu chuẩn thiết bị", "INV": "Vật tư và kho",
    "PUR": "Mua sắm", "DOC": "Tài liệu và văn bản", "CER": "Bằng cấp, chứng chỉ",
    "TRN": "Đào tạo", "PRJ": "Dự án, đề án", "RSK": "Rủi ro, sự cố, khắc phục",
    "CRM": "Khách hàng", "CASE": "Yêu cầu, khiếu nại và SLA", "EML": "Email và thông báo",
    "SYS": "Nền tảng: quy trình duyệt, nhật ký, tích hợp",
}

# Sơ đồ chủ đạo theo bảng "Tra cứu theo phân hệ" của tài liệu 07
PRIMARY = {
    "ORG": "CL01 ERD01 SQ01 SQ02 AC11", "IAM": "CL01 ERD02 SQ00 SQ02 SQ11 AC12",
    "HR": "CL02 ERD03 SQ01 SQ02 AC01", "TIME": "CL03 ERD04 SQ03 AC02",
    "PAY": "CL03 ERD05 SQ03 AC02", "FIN": "CL04 ERD06 SQ03 SQ04 AC02 AC03",
    "AST": "CL07 CL08 ERD07 ERD18 SQ05 SQ06 AC04 AC13", "INV": "CL06 ERD08 SQ04 SQ12 AC03 AC09",
    "PUR": "CL05 ERD09 ERD10 SQ04 AC03", "DOC": "CL09 ERD11 SQ11 AC08",
    "CER": "CL02 ERD12 SQ09 AC06", "TRN": "CL02 ERD13 SQ09 AC06",
    "PRJ": "CL10 ERD14 SQ13 AC10", "RSK": "CL10 ERD15 SQ10 SQ13 AC15",
    "CRM": "CL11 ERD16 SQ07 SQ10 AC05 AC07", "CASE": "CL11 ERD17 SQ10 AC07",
    "EQC": "CL08 ERD18 SQ05 SQ06 AC04 AC13", "EML": "CL12 ERD19 ERD20 SQ07 SQ08 AC05 AC14",
    "SYS": "CL09 CL12 ERD21 SQ00 SQ08 SQ11 AC00 AC12",
}

PHASE = {
    "ORG": "GĐ 1", "IAM": "GĐ 1", "HR": "GĐ 1 (Employee, Employee_Assignment) và GĐ 3 (phần còn lại)",
    "DOC": "GĐ 1", "SYS": "GĐ 1", "AST": "GĐ 2", "EQC": "GĐ 2",
    "EML": "GĐ 1 (Outbox_Event), GĐ 2 (Notification, Email_Message, Email_Attempt), GĐ 3 (mẫu, chiến dịch)",
    "CER": "GĐ 3", "TRN": "GĐ 3", "TIME": "GĐ 4", "PAY": "GĐ 4",
    "FIN": "GĐ 5", "PUR": "GĐ 1 (Partner) và GĐ 5 (phần còn lại)", "INV": "GĐ 5",
    "PRJ": "GĐ 6", "RSK": "GĐ 6", "CRM": "GĐ 6", "CASE": "GĐ 6",
}

DECISIONS = {
    "ORG": ["NV-01"], "IAM": ["KT-01", "NV-01"], "HR": ["NV-01"], "DOC": ["NV-03", "KT-04"],
    "SYS": ["NV-02"], "AST": ["D07", "D16"], "EQC": ["D07", "D16", "NV-03"], "EML": ["NV-04"],
    "TIME": ["NV-05"], "PAY": ["NV-05"], "FIN": ["NV-05"], "INV": ["NV-06"],
    "PRJ": ["NV-08"], "RSK": ["NV-07"], "CASE": ["NV-09"], "CER": [], "TRN": [], "PUR": [], "CRM": [],
}

AUDIT_SUFFIXES = ("_Created_At", "_Created_By_User_ID", "_Updated_At", "_Updated_By_User_ID", "_Row_Version")


def fr_sort_key(code):
    m = re.match(r"(FR|BR)-([A-Z]+)-(\d+)", code)
    return (m.group(1), m.group(2), int(m.group(3))) if m else (code, "", 0)


def split_codes(s):
    return [c.strip() for c in s.split(";") if c.strip()]


def compress(codes):
    """FR-ORG-001..008 -> 'FR-ORG-001 đến 008'."""
    groups = collections.OrderedDict()
    for c in sorted(set(codes), key=fr_sort_key):
        m = re.match(r"((?:FR|BR)-[A-Z]+)-(\d+)", c)
        if not m:
            groups.setdefault(c, []).append(None)
            continue
        groups.setdefault(m.group(1), []).append(m.group(2))
    out = []
    for prefix, nums in groups.items():
        nums = [n for n in nums if n]
        if not nums:
            out.append(prefix)
        elif len(nums) == 1:
            out.append(f"{prefix}-{nums[0]}")
        else:
            out.append(f"{prefix}-{nums[0]} đến {nums[-1]}")
    return "; ".join(out)


cat_by_code = {r["Mã"]: r for r in catalog}
all_fr = set()
for r in catalog:
    all_fr.update(c for c in split_codes(r["Yêu cầu liên quan"]) if c.startswith("FR-"))

os.makedirs(os.path.join(docs_dir, "modules"), exist_ok=True)
index_rows = []

for mod in ORDER:
    ents = [e for e in entities if e["module"] == mod]
    schema = ents[0]["schema"]
    n_fields = sum(len(fields_by_entity[e["name"]]) for e in ents)
    primary = PRIMARY[mod].split()
    mentions = [r["Mã"] for r in catalog if mod in [m.strip() for m in r["Phân hệ"].split(";")] and r["Mã"] not in primary]
    frs = sorted({c for r in catalog for c in split_codes(r["Yêu cầu liên quan"]) if c.startswith(f"FR-{mod}-")}, key=fr_sort_key)
    brs = sorted({c for code in primary for c in split_codes(cat_by_code[code]["Quy tắc liên quan"])}, key=fr_sort_key)

    lines = []
    lines.append(f"# {mod} · {NAMES[mod]}")
    lines.append("")
    lines.append("> Tệp sinh tự động từ docs/model (Model_Data_Excerpt.json, Quan_he_khoa_ngoai.csv, Danh_muc_so_do.csv).")
    lines.append("> Sửa mô hình nguồn rồi sinh lại; không sửa tay phần bảng.")
    lines.append("")
    lines.append(f"- **Schema SQL:** `{schema}`")
    lines.append(f"- **Số thực thể / trường:** {len(ents)} / {n_fields}")
    lines.append(f"- **Giai đoạn triển khai:** {PHASE[mod]}")
    lines.append(f"- **Sơ đồ chủ đạo:** {', '.join(primary)}")
    if mentions:
        lines.append(f"- **Sơ đồ khác có liên quan:** {', '.join(mentions)}")
    if frs:
        lines.append(f"- **Yêu cầu chức năng:** {compress(frs)} ({len(frs)} mã)")
    if brs:
        lines.append(f"- **Quy tắc trên sơ đồ chủ đạo:** {compress(brs)}")
    if DECISIONS[mod]:
        lines.append(f"- **Quyết định còn mở liên quan:** {', '.join(DECISIONS[mod])} (xem docs/decisions/open-decisions.md)")
    lines.append("")

    lines.append("## Thực thể")
    lines.append("")
    lines.append("| Thực thể | Mục đích | Trường | Khóa duy nhất theo phạm vi | Trường trạng thái |")
    lines.append("| --- | --- | --- | --- | --- |")
    for e in ents:
        fl = fields_by_entity[e["name"]]
        uk = ", ".join(f["name"] for f in fl if f["key"].startswith("UK")) or "—"
        st = ", ".join(f["name"] for f in fl if f["name"].endswith(("_Status", "_State"))) or "—"
        lines.append(f"| `{e['name']}` | {e['purpose']} | {len(fl)} | {uk} | {st} |")
    lines.append("")

    lines.append("## Trường nghiệp vụ")
    lines.append("")
    lines.append("Đã lược Company_ID, khóa chính và 5 trường dấu vết dùng chung (Created_At, Created_By_User_ID, Updated_At, Updated_By_User_ID, Row_Version).")
    lines.append("")
    for e in ents:
        lines.append(f"### {e['name']}")
        lines.append("")
        lines.append("| Trường | Kiểu | Bắt buộc | Khóa | Tham chiếu | Ý nghĩa |")
        lines.append("| --- | --- | --- | --- | --- | --- |")
        for f in fields_by_entity[e["name"]]:
            if f["key"] == "PK" or f["name"] == "Company_ID" or f["name"].endswith(AUDIT_SUFFIXES):
                continue
            req = "Có" if f["required"] else "Không"
            lines.append(f"| `{f['name']}` | {f['type']} | {req} | {f['key'] or ''} | {f['reference'] or ''} | {f['meaning']} |")
        lines.append("")

    poly = [(f["entity"], f["name"]) for e in ents for f in fields_by_entity[e["name"]]
            if f["name"].endswith(("_Source_Type", "_Source_ID", "_Resource_Type", "_Resource_ID"))]
    if poly:
        lines.append("## Liên kết đa loại (không tạo FK)")
        lines.append("")
        for ent, name in poly:
            lines.append(f"- `{ent}.{name}`")
        lines.append("")

    out_fk, in_fk = [], []
    for r in fks:
        if r["Phạm vi"] != "Nghiệp vụ":
            continue
        child_mod, parent_mod = module_of[r["Thực thể con"]], module_of[r["Thực thể cha"]]
        if child_mod == mod and parent_mod != mod:
            out_fk.append(r)
        elif parent_mod == mod and child_mod != mod:
            in_fk.append(r)
    lines.append("## Phụ thuộc khóa ngoại với phân hệ khác")
    lines.append("")
    if out_fk:
        lines.append("**Phân hệ này tham chiếu tới**")
        lines.append("")
        lines.append("| FK | Tới | Bắt buộc |")
        lines.append("| --- | --- | --- |")
        for r in out_fk:
            lines.append(f"| `{r['Thực thể con']}.{r['Trường khóa ngoại']}` | `{r['Thực thể cha']}` ({module_of[r['Thực thể cha']]}) | {r['Bắt buộc']} |")
        lines.append("")
    if in_fk:
        lines.append("**Phân hệ khác tham chiếu vào**")
        lines.append("")
        lines.append("| FK | Từ phân hệ | Bắt buộc |")
        lines.append("| --- | --- | --- |")
        for r in in_fk:
            lines.append(f"| `{r['Thực thể con']}.{r['Trường khóa ngoại']}` → `{r['Thực thể cha']}` | {module_of[r['Thực thể con']]} | {r['Bắt buộc']} |")
        lines.append("")
    if not out_fk and not in_fk:
        lines.append("Không có FK nghiệp vụ xuyên phân hệ.")
        lines.append("")

    notes = [(code, cat_by_code[code]["Ghi chú"]) for code in primary if cat_by_code[code]["Ghi chú"]]
    if notes:
        lines.append("## Ghi chú từ tài liệu 07")
        lines.append("")
        for code, note in notes:
            lines.append(f"- **{code}:** {note}")
        lines.append("")

    lines.append("## Sơ đồ nguồn")
    lines.append("")
    for code in primary:
        lines.append(f"- [{code} · {cat_by_code[code]['Tên']}](../diagrams/mermaid/{code}.mmd)")
    lines.append("")

    path = os.path.join(docs_dir, "modules", f"{mod}.md")
    with open(path, "w", encoding="utf-8") as fh:
        fh.write("\n".join(lines))
    index_rows.append((mod, NAMES[mod], schema, len(ents), n_fields, PHASE[mod]))

# docs/modules/README.md
idx = ["# Danh mục phân hệ", "",
       "Mỗi tệp tóm tắt thực thể, trường nghiệp vụ, FK xuyên phân hệ, sơ đồ và mã yêu cầu của một phân hệ.",
       "AI agent đọc tệp của phân hệ trước khi sửa mã thuộc phân hệ đó.", "",
       "| Mã | Phân hệ | Schema SQL | Thực thể | Trường | Giai đoạn |", "| --- | --- | --- | --- | --- | --- |"]
for mod, name, schema, ne, nf, phase in index_rows:
    idx.append(f"| [{mod}]({mod}.md) | {name} | `{schema}` | {ne} | {nf} | {phase} |")
idx.append("")
idx.append(f"Tổng: {len(entities)} thực thể, {len(data['fields'])} trường, {len(all_fr)} mã FR xuất hiện trong danh mục sơ đồ.")
idx.append("")
with open(os.path.join(docs_dir, "modules", "README.md"), "w", encoding="utf-8") as fh:
    fh.write("\n".join(idx))

# docs/diagrams/README.md
KIND = {"class": "Lớp", "erd": "ERD", "sequence": "Tuần tự", "activity": "Hoạt động"}
dl = ["# Danh mục 65 sơ đồ (tài liệu 07)", "",
      "Nguồn Mermaid nằm trong `mermaid/`. Xem trong VS Code bằng extension Markdown Preview Mermaid Support,",
      "hoặc kiểm tra cú pháp: `npx -p @mermaid-js/mermaid-cli mmdc -i mermaid/SQ06.mmd -o /tmp/SQ06.svg`.", "",
      "Đọc trước CL00, ERD00, SQ00, AC00. Thiết bị và kiểm định: CL08, ERD18, SQ05, SQ06, AC04, AC13.",
      "Email: CL12, ERD19, ERD20, SQ07, SQ08, AC05, AC14.", "",
      "| Mã | Loại | Tên | Phân hệ | Quy trình |", "| --- | --- | --- | --- | --- |"]
for r in catalog:
    dl.append(f"| [{r['Mã']}](mermaid/{r['Mã']}.mmd) | {KIND[r['Loại']]} | {r['Tên']} | {r['Phân hệ'].replace(';', ',')} | {r['Quy trình']} |")
dl.append("")
with open(os.path.join(docs_dir, "diagrams", "README.md"), "w", encoding="utf-8") as fh:
    fh.write("\n".join(dl))

print("modules:", len(index_rows), "FR codes:", len(all_fr))
