using System;
using UnityEngine;
namespace AutoQA
{
    [CreateAssetMenu(menuName = "AutoQA/Ollaya Settings")]
    public sealed class OllayaSettings : ScriptableObject
    {
        public string endpoint = "http://127.0.0.1:11435/v1/systemone";
        public string model = "laya";
        public int historyLimit = 6;
        public void Validate()
        {
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https") || string.IsNullOrWhiteSpace(model) || historyLimit < 0 || historyLimit > 50)
                throw new ArgumentException("Invalid Ollaya settings");
        }
    }
}
