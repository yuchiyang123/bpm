/** 頭像要帶身分去拿，不能直接放在 img 的網址裡。同一張只拿一次。 */
const cache = new Map<string, Promise<string>>();

export function usePhoto(user: () => string, photoId: () => string | null | undefined) {
  const session = useSession();
  const url = ref("");
  watch(photoId, async (id) => {
    url.value = "";
    if (!id) return;
    if (!cache.has(id)) cache.set(id, session.blob(`/people/photo?user=${encodeURIComponent(user())}`).then((b) => URL.createObjectURL(b)));
    try { const got = await cache.get(id)!; if (photoId() === id) url.value = got; } catch { cache.delete(id); }
  }, { immediate: true });
  return url;
}

/** 裁成正方形、縮到 256 像素再上傳，順便去掉照片裡的拍攝地點等資訊。 */
export async function squarePhoto(file: File): Promise<File> {
  const image = await createImageBitmap(file);
  const side = Math.min(image.width, image.height);
  const canvas = Object.assign(document.createElement("canvas"), { width: 256, height: 256 });
  const g = canvas.getContext("2d")!;
  g.fillStyle = "#fff";
  g.fillRect(0, 0, 256, 256);
  g.drawImage(image, (image.width - side) / 2, (image.height - side) / 2, side, side, 0, 0, 256, 256);
  image.close();
  const blob = await new Promise<Blob | null>((done) => canvas.toBlob(done, "image/jpeg", 0.88));
  return new File([blob!], "photo.jpg", { type: "image/jpeg" });
}
