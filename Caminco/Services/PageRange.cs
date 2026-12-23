using System.Text.RegularExpressions;

namespace Caminco.Services
{
    /// <summary>เลขหน้าที่ผู้ใช้พิมพ์ เช่น "3", "1-5", "1,3,5-8"</summary>
    public static class PageRange
    {
        /// <param name="pageCount">จำนวนหน้าทั้งหมด</param>
        /// <param name="pages">เลขหน้า (เริ่มที่ 1) เรียงจากน้อยไปมาก ไม่ซ้ำ</param>
        /// <param name="error">ข้อความบอกผู้ใช้เมื่ออ่านไม่ได้</param>
        /// <returns>false = รูปแบบผิด หรือมีหน้าที่ไม่มีในไฟล์ — ว่าง = ทุกหน้า</returns>
        public static bool TryParse(string? text, int pageCount, out IReadOnlyList<int> pages, out string error)
        {
            pages = [];
            error = "";
            // เลขไทย → เลขอารบิก และไม่สนช่องว่างรอบขีด ("1 - 5")
            var normalized = string.Concat((text ?? "").Select(c => c is >= '๐' and <= '๙' ? (char)('0' + (c - '๐')) : c));
            normalized = Regex.Replace(normalized, @"\s*[-–—]\s*", "-");

            var parts = normalized.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                pages = Enumerable.Range(1, pageCount).ToList();
                return true;
            }

            var result = new SortedSet<int>();
            foreach (var part in parts)
            {
                var match = Regex.Match(part, "^([0-9]{1,6})(?:-([0-9]{1,6}))?$");
                if (!match.Success)
                {
                    error = $"ไม่เข้าใจ \"{part}\"";
                    return false;
                }
                var from = int.Parse(match.Groups[1].Value);
                var to = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : from;
                if (from > to)
                    (from, to) = (to, from);
                if (from < 1 || to > pageCount)
                {
                    error = $"ไม่มีหน้า {(from < 1 ? from : to)}";
                    return false;
                }
                for (var page = from; page <= to; page++)
                    result.Add(page);
            }
            pages = result.ToList();
            return true;
        }
    }
}
