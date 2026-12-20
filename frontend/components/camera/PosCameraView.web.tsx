import { CameraView } from 'expo-camera';
import React from 'react';

import type { PosCameraViewProps } from './posCameraViewTypes';

export type { PosCameraViewProps } from './posCameraViewTypes';

/** Web camera view. expo-camera scans via BarcodeDetector with a barcode-detector fallback. */
export function PosCameraView(props: PosCameraViewProps) {
  return <CameraView {...(props as React.ComponentProps<typeof CameraView>)} />;
}
