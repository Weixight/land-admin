import 'package:flutter/services.dart';
import 'package:image_picker/image_picker.dart';
import 'package:material_ui/material_ui.dart';

import 'ui.dart';

typedef Photo = ({Uint8List bytes, String name});

/// Takes or chooses photos. A fake stands in for it in tests.
class PhotoPicker {
  const PhotoPicker();

  Future<Photo?> pick({required bool camera}) async {
    // Small enough to send over a weak network, and still sharp enough to read a survey plan.
    final file = await ImagePicker().pickImage(source: camera ? ImageSource.camera : ImageSource.gallery, maxWidth: 3500, maxHeight: 3500, imageQuality: 88);
    return file == null ? null : (bytes: await file.readAsBytes(), name: file.name);
  }
}

/// Two buttons to take or choose a photo, and the photo once there is one.
class PhotoField extends StatelessWidget {
  const PhotoField({super.key, required this.picker, required this.photo, required this.onChanged, this.height = 180});
  final PhotoPicker picker;
  final Photo? photo;
  final ValueChanged<Photo?> onChanged;
  final double height;

  Future<void> _pick(BuildContext context, {required bool camera}) async {
    try {
      final photo = await picker.pick(camera: camera);
      if (photo != null) onChanged(photo);
    } on PlatformException {
      if (context.mounted) say(context, 'Allow the ${camera ? 'camera' : 'photos'} for this app in the phone\'s settings.');
    }
  }

  @override
  Widget build(BuildContext context) => Column(crossAxisAlignment: CrossAxisAlignment.stretch, spacing: 8, children: [
        if (photo != null)
          ClipRRect(borderRadius: BorderRadius.circular(8), child: Image.memory(photo!.bytes, height: height, fit: BoxFit.cover, semanticLabel: 'The photo you chose')),
        Pair(
          OutlinedButton(key: const Key('take-photo'), onPressed: () => _pick(context, camera: true), child: Text(photo == null ? 'Take a photo' : 'Take it again')),
          OutlinedButton(key: const Key('choose-photo'), onPressed: () => _pick(context, camera: false), child: const Text('Choose a photo')),
        ),
      ]);
}
