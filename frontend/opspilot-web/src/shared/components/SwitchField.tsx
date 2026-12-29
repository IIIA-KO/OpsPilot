import { Switch } from "@base-ui/react/switch";
import { useId, type ReactNode } from "react";

interface SwitchFieldProps {
  label: string;
  hint: ReactNode;
  checked: boolean;
  disabled?: boolean;
  onChange: (checked: boolean) => void;
}

export function SwitchField({
  label,
  hint,
  checked,
  disabled = false,
  onChange,
}: SwitchFieldProps) {
  const id = useId();

  return (
    <div className="flex items-start gap-3">
      <Switch.Root
        checked={checked}
        disabled={disabled}
        onCheckedChange={onChange}
        aria-labelledby={`${id}-label`}
        aria-describedby={`${id}-hint`}
        className="mt-0.5 flex h-5.5 w-10 shrink-0 cursor-pointer items-center rounded-full border border-field bg-panel p-0.5 data-checked:border-accent data-checked:bg-accent data-disabled:cursor-not-allowed data-disabled:opacity-60"
      >
        <Switch.Thumb className="size-4 rounded-full bg-mute transition-transform data-checked:translate-x-4.5 data-checked:bg-on-accent motion-reduce:transition-none" />
      </Switch.Root>
      <div>
        <p id={`${id}-label`} className="font-medium">
          {label}
        </p>
        <p id={`${id}-hint`} className="text-[13px] text-mute">
          {hint}
        </p>
      </div>
    </div>
  );
}
