// Settings.cs — typed access to the "settings" block of data.json (flat name -> value map).
// Usage: appAdmin.instance.Settings.GetInt("timeOutLength", 30);

namespace SpotCMS
{
    public class Settings
    {
        private readonly JSON _json;

        public Settings(object values) { _json = new JSON(values); }

        public int GetInt(string key, int fallback = 0) => _json.getInt(key, fallback);
        public float GetFloat(string key, float fallback = 0f) => _json.getFloat(key, fallback);

        public string GetString(string key, string fallback = "")
        {
            var v = _json.getString(key);
            return string.IsNullOrEmpty(v) ? fallback : v;
        }

        public bool Has(string key) => _json.Has(key);
    }
}
