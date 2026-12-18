using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Labyrinth.Contracts;
using UnityEngine;

namespace Labyrinth.Player
{
    // The browser keeps the owner cookie. This only exchanges the room directory.
    internal sealed class BrowserRooms
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void LabyrinthDirectory(string method, string path, string body);
        [DllImport("__Internal")] static extern int LabyrinthCopy(string text);
        [DllImport("__Internal")] static extern void LabyrinthAddress(string room);
#endif

        [Serializable] sealed class ListBody { public Item[] rooms; }
        [Serializable] sealed class Item { public string id, name, seed; }

        internal struct Entry
        {
            public string Id, Name, Seed;
        }

        internal Entry[] Rooms;
        internal bool Busy;
        internal string Kind = "";
        internal string Problem;
        internal string CreatedId;

        internal static bool PublicSite =>
            (Application.absoluteURL ?? "").StartsWith("https://labyrinth.chrisvouga.dev", StringComparison.Ordinal);

        internal static string Api => PublicSite ? "/play/api/rooms" : "/api/rooms";

        internal static string Invite(string id) => PublicSite
            ? "https://labyrinth.chrisvouga.dev/play/#" + id
            : new Uri(Application.absoluteURL).GetLeftPart(UriPartial.Authority) + "/#" + id;

        internal bool Copy(string text)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return LabyrinthCopy(text) == 1;
#else
            return false;
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        internal static void Address(string room)
        {
            if (room != null && room.Length == 32) LabyrinthAddress(room);
        }
#endif

        internal void List() => Send("GET", Api, "", "list");
        internal void Create(string name, string seed) => Send("POST", Api, Body(name, seed), "create");
        internal void Delete(string id) => Send("DELETE", Api + "/" + id, "", "delete");

        void Send(string method, string path, string body, string kind)
        {
            if (Busy) return;
            Busy = true;
            Kind = kind;
            Problem = null;
            CreatedId = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            LabyrinthDirectory(method, path, body ?? "");
#else
            Busy = false;
            Problem = "Rooms are managed in the browser game.";
#endif
        }

        internal void Apply(string message)
        {
            Busy = false;
            CreatedId = null;
            int split = string.IsNullOrEmpty(message) ? -1 : message.IndexOf('\n');
            if (split <= 0 || !int.TryParse(message.Substring(0, split), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int status))
            {
                Problem = Failure(0);
                return;
            }
            string body = message.Substring(split + 1);
            try
            {
                if (Kind == "list" && status == 200) { Rooms = ReadList(body); return; }
                if (Kind == "create" && status == 201)
                {
                    var made = JsonUtility.FromJson<Item>(body);
                    if (!Known(made)) throw new FormatException();
                    CreatedId = made.id;
                    return;
                }
                if (Kind == "delete" && status == 204) { Rooms = null; return; }
            }
            catch (Exception) { status = 0; }
            Problem = Failure(status);
        }

        static Entry[] ReadList(string body)
        {
            var list = JsonUtility.FromJson<ListBody>(body);
            if (list?.rooms == null) throw new FormatException();
            var rooms = new Entry[list.rooms.Length];
            for (int i = 0; i < rooms.Length; ++i)
            {
                var item = list.rooms[i];
                if (!Known(item)) throw new FormatException();
                rooms[i] = new Entry
                {
                    Id = item.id, Name = item.name,
                    Seed = string.IsNullOrEmpty(item.seed) ? null : item.seed
                };
            }
            return rooms;
        }

        static bool Known(Item item)
        {
            if (item == null || string.IsNullOrEmpty(item.id) || item.id.Length != 32 || string.IsNullOrEmpty(item.name))
                return false;
            for (int i = 0; i < item.id.Length; ++i)
            {
                char c = item.id[i];
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            }
            if (string.IsNullOrEmpty(item.seed)) return true;
            try { return StartOptions.Digits(Rules.ParseSeed(item.seed)) == item.seed; }
            catch (FormatException) { return false; }
        }

        static string Body(string name, string seed)
        {
            var json = new StringBuilder();
            json.Append("{\"name\":").Append(Quote(name));
            if (seed != null) json.Append(",\"seed\":").Append(Quote(seed));
            json.Append('}');
            return json.ToString();
        }

        static string Quote(string value)
        {
            var json = new StringBuilder(value.Length + 2);
            json.Append('"');
            for (int i = 0; i < value.Length; ++i)
            {
                char c = value[i];
                if (c == '\\' || c == '"') json.Append('\\').Append(c);
                else json.Append(c);
            }
            json.Append('"');
            return json.ToString();
        }

        string Failure(int status) => status switch
        {
            400 => "Check the room name and island seed, then try again.",
            403 => "Open Labyrinth at its original address to manage rooms.",
            409 => "This browser didn’t keep the room cookie. Allow site data for this address and try again.",
            429 => "Please wait a minute before creating another room.",
            _ => Kind switch
            {
                "create" => "Couldn’t confirm room creation. Refresh your saved rooms before trying again.",
                "delete" => "Couldn’t delete this room. Refresh your saved rooms and try again.",
                _ => "Couldn’t load saved rooms. You can still join by invitation."
            }
        };
    }
}
