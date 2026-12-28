const PICTURE_SIZE = 256

/** Scales a picture to a small square PNG, and cuts off what doesn't fit. */
export function cropToSquare(file: File) {
  return drawSquare(file, (width, height) => Math.min(width, height))
}

/** Scales a picture to a small square PNG, with transparent edges where it isn't square. */
export function fitIntoSquare(file: File) {
  return drawSquare(file, (width, height) => Math.max(width, height))
}

async function drawSquare(file: File, getSide: (width: number, height: number) => number) {
  const image = await readImage(file)
  const scale = PICTURE_SIZE / getSide(image.width, image.height)
  const width = image.width * scale
  const height = image.height * scale

  const canvas = new OffscreenCanvas(PICTURE_SIZE, PICTURE_SIZE)
  const context = canvas.getContext('2d')!
  context.imageSmoothingQuality = 'high'
  context.drawImage(image, (PICTURE_SIZE - width) / 2, (PICTURE_SIZE - height) / 2, width, height)
  return canvas.convertToBlob({ type: 'image/png' }) // PNG, because a logo can be transparent
}

async function readImage(file: File) {
  try {
    return await createImageBitmap(file)
  } catch {
    throw new Error('This picture format isn’t supported.')
  }
}
