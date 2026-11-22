using System;
using System.Collections.Generic;
using UnityEngine;
namespace AutoQA {
    [CreateAssetMenu(menuName = "AutoQA/Run Config")]
    public sealed class QARunConfig : ScriptableObject
    {
        public string initialScene = "MainMenuScene";
        public int maxSteps = 100;
        public OllayaSettings ollaya;
        public float totalTimeoutSeconds = 120, readinessTimeoutSeconds = 15,
            decisionTimeoutSeconds = 10, commandTimeoutSeconds = 10, delayBetweenActionsSeconds;
        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(initialScene) || maxSteps <= 0) throw new ArgumentException("Invalid scene or step limit");
            foreach (var v in new[] { totalTimeoutSeconds, readinessTimeoutSeconds, decisionTimeoutSeconds, commandTimeoutSeconds })
                if (!Valid(v) || v == 0) throw new ArgumentException("Timeouts must be finite and positive");
            if (!Valid(delayBetweenActionsSeconds)) throw new ArgumentException("Invalid action delay");
        }
        internal static bool Valid(float v) => !float.IsNaN(v) && !float.IsInfinity(v) && v >= 0;
    }
}

