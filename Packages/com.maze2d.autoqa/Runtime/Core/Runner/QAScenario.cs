using System;
using UnityEngine;
namespace AutoQA {
    [CreateAssetMenu(menuName = "AutoQA/Scenario")]
    public sealed class QAScenario : ScriptableObject
    {
        public string id;
        [TextArea(3, 8)] public string goal;
        public TextAsset testData;
        public TextAsset gameDescription;
        public QARunConfig config;
        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(goal) || !config) throw new ArgumentException("Scenario requires ID, goal and config");
            config.Validate();
        }
    }
}

