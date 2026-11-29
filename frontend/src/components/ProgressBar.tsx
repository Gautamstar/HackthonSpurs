import "./ProgressBar.css";

interface ProgressBarProps {
  /** Percentage 0–100, or null for an indeterminate (still working) bar. */
  percent: number | null;
  tone?: "ok" | "accent" | "danger" | "muted";
  label: string;
}

/** Accessible progress bar; indeterminate while the worker reports no fraction. */
export function ProgressBar({ percent, tone = "accent", label }: ProgressBarProps) {
  const value = percent === null ? undefined : Math.min(100, Math.max(0, Math.round(percent)));
  return (
    <div
      className={`progress progress--${tone}`}
      role="progressbar"
      aria-label={label}
      aria-valuemin={0}
      aria-valuemax={100}
      aria-valuenow={value}
      aria-valuetext={value === undefined ? undefined : `${value}%`}
    >
      <span
        className={`progress__fill${value === undefined ? " progress__fill--indeterminate" : ""}`}
        style={value === undefined ? undefined : { width: `${value}%` }}
      />
    </div>
  );
}
