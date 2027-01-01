/** The sizes a scene of a flight keeps its pictures at, where it is not all of them: for the gallery, and for the program held against it. */
export const keptSizes: Record<string, [number, number][]> = {
  before: [[1280, 800], [1024, 768], [800, 1280], [390, 844]], away: [[1024, 768], [390, 844]], emergency: [[1280, 800], [800, 1280], [390, 844]], missing: [[1392, 814], [800, 1280], [390, 844]], dispatch: [[1280, 800], [800, 1280], [390, 844]], starting: [[1280, 800], [1024, 768], [390, 844]], stages: [[1392, 814], [800, 1280], [390, 844]], atc: [[1392, 814], [1024, 768], [800, 1280], [390, 844]], light: [[1392, 814], [390, 844]], carried: [[1392, 814], [800, 1280], [390, 844]],
  ending: [[1280, 800], [1024, 768], [390, 844]], going: [[1280, 800], [800, 1280], [390, 844]], foot: [[1024, 768], [390, 844], [1393, 800], [1920, 1080]],
};
