using System;
using System.Drawing;

namespace WorkReminder
{
    /// <summary>Eisenhower-style priority quadrant for an ongoing task.</summary>
    public enum TrackingQuadrant
    {
        Q1 = 1, // important + urgent
        Q2 = 2, // important + not urgent
        Q3 = 3, // urgent + not important
        Q4 = 4  // neither
    }

    /// <summary>Single source of truth for quadrant labels, guidance and palette.</summary>
    public static class TrackingPriority
    {
        public static TrackingQuadrant Of(ScheduleItem item)
        {
            if (item.Important && item.Urgent) return TrackingQuadrant.Q1;
            if (item.Important) return TrackingQuadrant.Q2;
            if (item.Urgent) return TrackingQuadrant.Q3;
            return TrackingQuadrant.Q4;
        }

        public static string Name(TrackingQuadrant q)
        {
            if (q == TrackingQuadrant.Q1) return "重要且紧急";
            if (q == TrackingQuadrant.Q2) return "重要不紧急";
            if (q == TrackingQuadrant.Q3) return "紧急不重要";
            return "不紧急不重要";
        }

        public static string Advice(TrackingQuadrant q)
        {
            if (q == TrackingQuadrant.Q1) return "优先处理，集中精力尽快推进";
            if (q == TrackingQuadrant.Q2) return "安排明确时间，持续稳定推进";
            if (q == TrackingQuadrant.Q3) return "尽快处理，或委派与简化流程";
            return "有余力再做，避免占用重要事项的时间";
        }

        public static string Badge(TrackingQuadrant q)
        {
            return "Q" + ((int)q) + " · " + Name(q);
        }

        public static Color Accent(TrackingQuadrant q)
        {
            if (q == TrackingQuadrant.Q1) return Theme.Coral;
            if (q == TrackingQuadrant.Q2) return Theme.Green;
            if (q == TrackingQuadrant.Q3) return Theme.Amber;
            return Theme.Hex("#758A98");
        }

        public static Color Dark(TrackingQuadrant q)
        {
            if (q == TrackingQuadrant.Q1) return Theme.CoralDark;
            if (q == TrackingQuadrant.Q2) return Theme.GreenDark;
            if (q == TrackingQuadrant.Q3) return Theme.Hex("#956316");
            return Theme.Hex("#506775");
        }

        public static Color Soft(TrackingQuadrant q)
        {
            if (q == TrackingQuadrant.Q1) return Theme.CoralSoft;
            if (q == TrackingQuadrant.Q2) return Theme.GreenSoft;
            if (q == TrackingQuadrant.Q3) return Theme.AmberSoft;
            return Theme.Hex("#EEF3F6");
        }
    }
}
