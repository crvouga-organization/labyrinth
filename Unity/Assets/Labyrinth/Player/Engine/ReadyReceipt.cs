using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace Labyrinth.Player
{
    [Serializable]
    internal sealed class ReadyReceipt
    {
        public string seed, profile;
        public int seat, frame, width, height;
        public uint run;
        public ulong tick;
        public bool offscreen, silent, hosted;

        public Task Publish(string directory)
        {
            string json = JsonUtility.ToJson(this);
            return Task.Run(() =>
            {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "player-ready.json");
                string temp = path + "." + Guid.NewGuid().ToString("N");
                try
                {
                    File.WriteAllText(temp, json);
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                }
                finally { File.Delete(temp); }
            });
        }
    }
}
