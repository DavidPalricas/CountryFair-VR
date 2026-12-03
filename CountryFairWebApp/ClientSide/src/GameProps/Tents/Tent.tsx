import { useGLTF } from "@react-three/drei";
import { createInstancedModel } from "../Performance/createInstancedModel";
import { FairWorker } from "../FairWorker";


/** Expects public/models/Tent.glb. */
const TENT_MODEL = "/models/Tent.glb";

// The model comes out of Blender in metres (2.66 wide, 3.8 tall with the flag). Unity scales it
// 300x relative to the old tent model (ConfigTent/MiniGameTent prefabs), which here was drawn at
// 0.002, so 0.002 * 300 keeps both models in the same proportion as in the game.
const MODEL_SCALE = 0.6;

/* The four mini-game tents are drawn as instances: 2 draw calls for all of them. */
const TentModel = createInstancedModel(TENT_MODEL, 8);

/** Must wrap every <Tent> in the scene (see GameScreen). */
export const TentInstances = TentModel.Provider;

type TentProps = {
    /** World-space position of the tent base. */
    position: [number, number, number];
    /** Euler rotation in radians. */
    rotation?: [number, number, number];
    /** Uniform multiplier applied on top of MODEL_SCALE. */
    scale?: number;
};

/**
 * The tent shell itself: the GLTF model (which has its own closed interior) and a fair
 * worker standing beside it. Purely visual — the drag behaviour lives in `MiniGameTent`,
 * which wraps this.
 */
export function Tent({ position = [0, 0, 0], rotation = [0, 0, 0], scale = 1 }: TentProps) {
    return (
        <group position={position} rotation={rotation} scale={scale}>
            {/* hittable: the tent body is what the therapist grabs to start a drag. */}
            <TentModel.Instance hittable scale={MODEL_SCALE} />
            <FairWorker position={[-1, 0, 1]} rotation={[0, 0, 0]} scale={0.35} />
        </group>
    );
}


useGLTF.preload(TENT_MODEL);
