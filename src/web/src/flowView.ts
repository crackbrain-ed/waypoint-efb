// The flow that Flows looks at. It is held above the pages, so a look elsewhere and a lock leave it as it was. The page takes it from here.
import { createContext } from 'react';
import type { ScenarioId } from './viewModel.ts';

export interface FlowView {
  scenario: ScenarioId;
  /** The network as it was chosen last, while a free flight hides it. */
  online?: boolean;
  pick: (picked: ScenarioId, online: boolean) => void;
}
export const FlowContext = createContext<FlowView>({ scenario: 'justFly', pick: () => {} });

/** The form before a flight says here which flow it has, and null when it goes. The lines over the head name the apps of that one. */
export const FormFlowContext = createContext<(scenario: ScenarioId | null) => void>(() => {});
