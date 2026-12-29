import type { ProviderKind } from "./api";

export interface Preset {
  label: string;
  kind: ProviderKind;
  name: string;
  baseUrl: string;
}

export const presets = {
  anthropic: {
    label: "Anthropic (Claude)",
    kind: "anthropic",
    name: "Claude",
    baseUrl: "https://api.anthropic.com",
  },
  openai: {
    label: "OpenAI",
    kind: "openai-compatible",
    name: "OpenAI",
    baseUrl: "https://api.openai.com/v1",
  },
  gemini: {
    label: "Google Gemini",
    kind: "openai-compatible",
    name: "Gemini",
    baseUrl: "https://generativelanguage.googleapis.com/v1beta/openai",
  },
  own: {
    label: "Your own model server",
    kind: "openai-compatible",
    name: "",
    baseUrl: "",
  },
} satisfies Record<string, Preset>;

export type PresetId = keyof typeof presets;

export const presetIds = Object.keys(presets) as PresetId[];
