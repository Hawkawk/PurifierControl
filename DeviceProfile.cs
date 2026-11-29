using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace PurifierControl
{
    using Map = Dictionary<string, object>;

    public sealed class MiotProperty
    {
        public int Service { get; set; }
        public int Property { get; set; }
        internal bool Valid { get { return Service > 0 && Property > 0; } }
    }

    public sealed class MiotLevel
    {
        public int Value { get; set; }
        public string Label { get; set; }
    }

    public sealed class DeviceProfile
    {
        internal const string LegacyModel = "zhimi.airp.rma3";
        private static readonly string[] LegacyLabels = {
            "3–4", "4–7", "6–10", "7–13", "9–15", "10–18", "13–22", "14–25",
            "16–27", "18–30", "19–33", "21–36", "23–40", "25–43", "26–45"
        };
        public string Id { get; set; }
        public string Name { get; set; }
        public string Model { get; set; }
        public string SpecType { get; set; }
        public string Home { get; set; }
        public bool Online { get; set; }
        public string Account { get; set; }
        public MiotProperty Power { get; set; }
        public MiotProperty Mode { get; set; }
        public MiotProperty Fan { get; set; }
        public int? RequiredMode { get; set; }
        public List<MiotLevel> Levels { get; set; }
        public List<MiotLevel> Modes { get; set; }
        public int? LastLevel { get; set; }

        internal int LevelCount { get { return Levels == null ? 0 : Levels.Count; } }
        internal bool Controllable { get { return !String.IsNullOrWhiteSpace(Id) && Power != null && Power.Valid; } }
        internal string Key
        {
            get
            {
                using (var hash = SHA256.Create())
                    return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Account + "\n" + Id))).Replace("-", "").ToLowerInvariant();
            }
        }
        internal string LevelLabel(int index) { return index >= 0 && index < LevelCount ? Levels[index].Label : ""; }
        internal string LevelNumber(int index) { return index >= 0 && index < LevelCount ? "第 " + Levels[index].Value + " 档" : "未知档位"; }
        internal string LevelText(int index)
        {
            string label = LevelLabel(index);
            return String.IsNullOrEmpty(label) ? LevelNumber(index) : LevelNumber(index) + " · " + label;
        }

        internal void ReadSpecification(Map spec)
        {
            var properties = MiotJson.Records(spec, "services")
                .SelectMany(service => MiotJson.Records(service, "properties").Select(p => new SpecProperty(service, p)))
                .Where(p => p.Id.Valid).ToList();
            Power = properties.Where(p => p.Name == "on" && p.Access("read") && p.Access("write") && p.Format == "bool")
                .OrderByDescending(p => p.Service == "air-purifier").Select(p => p.Id).FirstOrDefault();
            var mode = properties.FirstOrDefault(p => p.Name == "mode" && p.Access("read")
                && (Power == null || p.Id.Service == Power.Service));
            Mode = mode == null ? null : mode.Id;
            Modes = mode == null ? new List<MiotLevel>() : mode.Choices;
            var favorite = mode != null && mode.Access("write") ? mode.ModeValue("favorite", "custom", "最爱", "自定义") : null;
            var manual = mode != null && mode.Access("write") ? mode.ModeValue("manual", "手动") : null;
            Levels = new List<MiotLevel>();
            Fan = null;
            RequiredMode = null;
            foreach (var fan in properties.Where(p => p.Access("read") && p.Access("write") && p.Numeric)
                .OrderByDescending(p => p.IsFavorite).ThenByDescending(p => p.Name == "manual-level"))
            {
                if (fan.Name != "fan-level" && fan.Name != "favorite-level" && fan.Name != "favorite-fan-level"
                    && fan.Name != "fav-level" && fan.Name != "manual-level")
                    continue;
                if (fan.IsFavorite && !favorite.HasValue) continue;
                var values = fan.Choices;
                if (values.Count == 0) continue;
                Fan = fan.Id;
                RequiredMode = fan.IsFavorite ? favorite : manual;
                Levels = values;
                break;
            }
        }

        internal void ApplyLegacySpecification()
        {
            Power = new MiotProperty { Service = 2, Property = 1 };
            Mode = new MiotProperty { Service = 2, Property = 4 };
            Fan = new MiotProperty { Service = 11, Property = 1 };
            RequiredMode = 2;
            Modes = new List<MiotLevel> {
                new MiotLevel { Value = 0, Label = "自动" }, new MiotLevel { Value = 1, Label = "睡眠" }, new MiotLevel { Value = 2, Label = "最爱" }
            };
            Levels = LegacyLabels.Select((label, value) => new MiotLevel { Value = value, Label = label }).ToList();
        }

        private sealed class SpecProperty
        {
            internal readonly MiotProperty Id;
            internal readonly string Service, Name, Format;
            private readonly Map data;
            internal SpecProperty(Map service, Map data)
            {
                this.data = data;
                Id = new MiotProperty { Service = MiotJson.Number(service, "iid", 0), Property = MiotJson.Number(data, "iid", 0) };
                Service = Segment(MiotJson.String(service, "type"));
                Name = Segment(MiotJson.String(data, "type"));
                Format = MiotJson.String(data, "format");
            }
            private static string Segment(string urn) { return urn.Split(':').Skip(3).FirstOrDefault() ?? ""; }
            internal bool Numeric { get { return Format.StartsWith("uint", StringComparison.Ordinal) || Format.StartsWith("int", StringComparison.Ordinal); } }
            internal bool IsFavorite
            {
                get { return Name.StartsWith("favorite", StringComparison.Ordinal) || Name.StartsWith("fav-", StringComparison.Ordinal)
                    || Service.Contains("favorite"); }
            }
            internal bool Access(string access) { return MiotJson.Items(data, "access").OfType<string>().Contains(access); }
            internal int? ModeValue(params string[] names)
            {
                foreach (var item in MiotJson.Records(data, "value-list"))
                    if (names.Any(name => String.Equals(name, MiotJson.String(item, "description"), StringComparison.OrdinalIgnoreCase)
                        || String.Equals(name, MiotJson.String(item, "comment"), StringComparison.OrdinalIgnoreCase)))
                        return MiotJson.Number(item, "value", Int32.MinValue) == Int32.MinValue ? (int?)null : MiotJson.Number(item, "value", -1);
                return null;
            }
            internal List<MiotLevel> Choices
            {
                get
                {
                    var choices = MiotJson.Records(data, "value-list").Select(item => {
                        string label = MiotJson.String(item, "comment");
                        if (String.IsNullOrWhiteSpace(label)) label = MiotJson.String(item, "description");
                        if (label.Any(Char.IsDigit)) label = label.Replace('-', '–');
                        return new MiotLevel { Value = MiotJson.Number(item, "value", Int32.MinValue), Label = label };
                    }).Where(item => item.Value != Int32.MinValue).GroupBy(item => item.Value)
                        .Select(items => items.First()).OrderBy(item => item.Value).Take(102).ToList();
                    if (choices.Count > 0) return choices.Count <= 101 ? choices : new List<MiotLevel>();
                    object[] range = MiotJson.Items(data, "value-range").ToArray();
                    int min, max, step;
                    if (range.Length == 3 && Int32.TryParse(Convert.ToString(range[0]), out min)
                        && Int32.TryParse(Convert.ToString(range[1]), out max) && Int32.TryParse(Convert.ToString(range[2]), out step)
                        && min >= 0 && max >= min && step >= 1 && ((long)max - min) / step <= 100)
                        for (long value = min; value <= max; value += step) choices.Add(new MiotLevel { Value = (int)value, Label = "" });
                    return choices;
                }
            }
        }
    }

    internal static class MiotJson
    {
        internal static object Get(Map data, string name)
        {
            object value;
            return data != null && data.TryGetValue(name, out value) ? value : null;
        }
        internal static string String(Map data, string name) { return Convert.ToString(Get(data, name), CultureInfo.InvariantCulture) ?? ""; }
        internal static int Number(Map data, string name, int fallback)
        {
            int value;
            return Int32.TryParse(String(data, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
        }
        internal static IEnumerable<object> Items(Map data, string name)
        {
            var list = Get(data, name) as IList;
            return list == null ? Enumerable.Empty<object>() : list.Cast<object>();
        }
        internal static IEnumerable<Map> Records(Map data, string name) { return Items(data, name).OfType<Map>(); }
    }

    internal static class AppFiles
    {
        internal static JavaScriptSerializer Json { get { return new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }; } }

        internal static T Read<T>(string path) where T : class
        {
            try { return File.Exists(path) ? Json.Deserialize<T>(File.ReadAllText(path)) : null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }

        internal static void Write(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            File.WriteAllBytes(temporary, bytes);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        internal static void WriteJson(string path, object data) { Write(path, Encoding.UTF8.GetBytes(Json.Serialize(data))); }
    }
}
