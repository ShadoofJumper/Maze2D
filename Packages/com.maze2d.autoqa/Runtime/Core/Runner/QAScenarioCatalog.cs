using System;
using System.Collections.Generic;
using UnityEngine;
namespace AutoQA {
    [CreateAssetMenu(menuName = "AutoQA/Scenario Catalog")]
    public sealed class QAScenarioCatalog : ScriptableObject
    {
        public List<QAScenario> scenarios = new List<QAScenario>();
        public QAScenario Find(string id)
        {
            var ids = new HashSet<string>(); QAScenario found = null;
            foreach (var s in scenarios) { if (!s || !ids.Add(s.id)) throw new ArgumentException("Missing scenario or duplicate ID"); if (s.id == id) found = s; }
            return found ? found : throw new ArgumentException("Unknown scenario: " + id);
        }
    }
}

