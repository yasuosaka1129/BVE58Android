# Vehicle consist model manifest

The Unity runtime does not infer a body model path from `Vehicle.txt`. BVE vehicle files do not provide one universal body-model field, so the selected vehicle folder can optionally contain a file named `consist.txt` beside `Vehicle.txt`.

## Format

The first line must be:

```text
BveTs VehicleModels 1.0
Car = "Models/car01.x"
Car = "Models/car02.x"
Car = "Models/car03.x"
```

Add exactly one `Car` entry for each car, ordered from the front of the train to the rear. Each path is relative to the folder containing `consist.txt`; paths must remain inside the selected `Scenarios` folder.

Example layout:

```text
Scenarios/
  MyRoute/
    Vehicle/
      Vehicle.txt
      consist.txt
      Models/
        car01.x
        car02.x
        car03.x
        Textures/
          body.png
          underframe.dds
```

Texture references inside each `.x` model are resolved relative to that model and then against the Scenarios path index. The currently supported material texture subset is PNG/JPEG, uncompressed 24/32-bit BMP, and DXT1/DXT3/DXT5 DDS. Texture and model import failures are reported as diagnostics.

## Runtime behavior and limits

- If the manifest is absent, invalid, or has a car count different from the loaded consist, the runtime keeps the generic placeholder train and reports why.
- Each imported car model is attached to its corresponding consist car and follows the train's sampled rail pose.
- The manifest supplies body models only. Bogies, couplers, door animation, interior parts and other independently animated pieces need explicit model groups/configuration; they are not inferred from a single body `.x` file.
- Text and uncompressed binary `.x` mesh subsets are supported. Compressed `.x`, complete DirectX template/material features, skinning and animation are not yet equivalent to BVE5.8.
- This manifest is an application-specific optional extension, not a standard BVE5.8 Vehicle.txt field.