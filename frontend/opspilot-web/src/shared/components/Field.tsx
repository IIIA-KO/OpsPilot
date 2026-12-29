import { ChevronDown, Eye, EyeOff } from "lucide-react";
import {
  useEffect,
  useId,
  useRef,
  useState,
  type ComponentProps,
  type ReactNode,
} from "react";

interface Labelled {
  label: string;
  hint?: ReactNode;
  error?: string | undefined;
}

const control =
  "min-h-10 w-full min-w-0 rounded-ui border bg-panel px-2.5 py-2 font-normal text-ink disabled:opacity-60 pointer-coarse:min-h-11 pointer-coarse:text-base";

interface FrameProps extends Labelled {
  id: string;
  children: ReactNode;
}

function Frame({ id, label, hint, error, children }: FrameProps) {
  return (
    <div className="grid content-start gap-1">
      <label htmlFor={id} className="font-medium">
        {label}
      </label>
      {children}
      {hint !== undefined && (
        <p id={`${id}-hint`} className="text-[13px] text-mute">
          {hint}
        </p>
      )}
      {error !== undefined && (
        <p id={`${id}-error`} className="text-[13px] font-medium text-bad">
          {error}
        </p>
      )}
    </div>
  );
}

function describe(id: string, { hint, error }: Labelled) {
  const ids = [
    hint === undefined ? "" : `${id}-hint`,
    error === undefined ? "" : `${id}-error`,
  ].filter(Boolean);

  return {
    "aria-invalid": error !== undefined,
    "aria-describedby": ids.length > 0 ? ids.join(" ") : undefined,
    className: `${control} ${error === undefined ? "border-field" : "border-bad"}`,
  };
}

export function TextField({
  label,
  hint,
  error,
  ...rest
}: Labelled & Omit<ComponentProps<"input">, "id" | "className">) {
  const id = useId();

  return (
    <Frame id={id} label={label} hint={hint} error={error}>
      <input id={id} type="text" {...rest} {...describe(id, { label, hint, error })} />
    </Frame>
  );
}

export function PasswordField({
  label,
  hint,
  error,
  ...rest
}: Labelled & Omit<ComponentProps<"input">, "id" | "className" | "type">) {
  const id = useId();
  const button = useRef<HTMLButtonElement>(null);
  const [shown, setShown] = useState(false);
  const { className, ...described } = describe(id, { label, hint, error });
  const Icon = shown ? EyeOff : Eye;
  useEffect(() => {
    const form = button.current?.form;
    const hide = () => {
      setShown(false);
    };
    form?.addEventListener("submit", hide);

    return () => {
      form?.removeEventListener("submit", hide);
    };
  }, []);

  return (
    <Frame id={id} label={label} hint={hint} error={error}>
      <div className="relative">
        <input
          id={id}
          type={shown ? "text" : "password"}
          spellCheck={false}
          autoCapitalize="none"
          {...rest}
          {...described}
          className={`${className} pr-11`}
        />
        <button
          ref={button}
          type="button"
          aria-label={`${shown ? "Hide" : "Show"} ${label}`}
          aria-controls={id}
          disabled={rest.disabled}
          onClick={() => {
            setShown(!shown);
          }}
          className="absolute inset-y-px right-px grid w-10 place-items-center rounded-ui text-mute transition-colors duration-150 hover:text-ink focus-visible:-outline-offset-3"
        >
          <Icon size={18} aria-hidden="true" />
        </button>
      </div>
    </Frame>
  );
}

// Browsers draw their own select with another height, indent and arrow.
export function Select({
  frame = "",
  className = "",
  ...rest
}: ComponentProps<"select"> & { frame?: string }) {
  return (
    <div className={`relative ${frame}`}>
      <select {...rest} className={`${className} appearance-none pr-8 text-ellipsis`} />
      <ChevronDown
        size={16}
        aria-hidden="true"
        className="pointer-events-none absolute top-1/2 right-2.5 -translate-y-1/2 text-mute"
      />
    </div>
  );
}

export function SelectField({
  label,
  hint,
  error,
  children,
  ...rest
}: Labelled & Omit<ComponentProps<"select">, "id" | "className">) {
  const id = useId();

  return (
    <Frame id={id} label={label} hint={hint} error={error}>
      <Select id={id} {...rest} {...describe(id, { label, hint, error })}>
        {children}
      </Select>
    </Frame>
  );
}

export function TextAreaField({
  label,
  hint,
  error,
  ...rest
}: Labelled & Omit<ComponentProps<"textarea">, "id" | "className">) {
  const id = useId();
  const { className, ...described } = describe(id, { label, hint, error });

  return (
    <Frame id={id} label={label} hint={hint} error={error}>
      <textarea
        id={id}
        rows={3}
        {...rest}
        {...described}
        className={`${className} field-sizing-content min-h-20`}
      />
    </Frame>
  );
}
