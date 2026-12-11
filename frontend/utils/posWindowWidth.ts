import { useWindowDimensions } from 'react-native';

/** Window width in dp. Table canvas starts at 768. */
export function usePosWindowWidth(): number {
  return useWindowDimensions().width;
}
