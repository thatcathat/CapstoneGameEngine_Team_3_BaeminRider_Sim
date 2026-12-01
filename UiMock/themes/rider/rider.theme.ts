// The rider theme. `astryx experimental theme editor` wrote this file once and never changes it again.
// The checked settings live in rider.settings.json and the generated rider.settings.ts;
// change them with `astryx experimental theme editor set rider ...`. Add your own changes below: they win over the settings.
import {defineTheme} from '@astryxdesign/core/theme';
import {riderSettings} from './rider.settings';

export const riderTheme = defineTheme({
  extends: riderSettings,
  name: 'rider',
});
