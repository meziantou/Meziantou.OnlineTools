export async function create(contentStreamReference, contentType) {
    const arrayBuffer = await contentStreamReference.arrayBuffer();
    return URL.createObjectURL(new Blob([arrayBuffer], { type: contentType }));
}

export function revoke(url) {
    URL.revokeObjectURL(url);
}
